using Asher.Services.Application;
using Asher.Services.Application.Contracts;
using Asher.Services.Hosting;
using System.Collections.Concurrent;
using System.Text.Json;

namespace Asher.Host.Jsonl
{
    internal sealed class JsonlHostSession
    {
        private readonly IAsherApplication _application;
        private readonly SemaphoreSlim _stdoutLock = new(1, 1);
        private readonly ConcurrentDictionary<string, CancellationTokenSource> _operations = new();
        private readonly ConcurrentDictionary<Task, byte> _inFlightTasks = new();
        private volatile bool _shutdownRequested;

        public JsonlHostSession(IAsherApplication application)
        {
            _application = application;
        }

        public async Task RunAsync(CancellationToken cancellationToken)
        {
            await WriteStdoutAsync(new JsonlEventMessage { Event = "ready" });

            while (!cancellationToken.IsCancellationRequested && !_shutdownRequested)
            {
                string? line;
                try
                {
                    line = await Console.In.ReadLineAsync(cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (line == null)
                    break;

                if (string.IsNullOrWhiteSpace(line))
                    continue;

                if (IsConcurrentMethod(TryGetMethod(line)))
                    TrackInFlight(Task.Run(() => HandleLineAsync(line)));
                else
                    await HandleLineAsync(line);

                if (_shutdownRequested)
                    break;
            }

            await WaitForOperationsAsync();
        }

        private static string? TryGetMethod(string line)
        {
            try
            {
                using var document = JsonDocument.Parse(line);
                return document.RootElement.ValueKind == JsonValueKind.Object
                       && document.RootElement.TryGetProperty("method", out var method)
                       && method.ValueKind == JsonValueKind.String
                    ? method.GetString()
                    : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private static bool IsConcurrentMethod(string? method) =>
            method is JsonlProtocol.Methods.GetMods
                or JsonlProtocol.Methods.SetModEnabled
                or JsonlProtocol.Methods.GetContentPatcherState
                or JsonlProtocol.Methods.GetContentReplacements
                or JsonlProtocol.Methods.GetAudioManagerState
                or JsonlProtocol.Methods.ImportAudioReplacement
                or JsonlProtocol.Methods.RemoveAudioReplacement
                or JsonlProtocol.Methods.SetAudioReplacementGain
                or JsonlProtocol.Methods.InspectAudioFile
                or JsonlProtocol.Methods.AddContentReplacement
                or JsonlProtocol.Methods.UpdateContentReplacement
                or JsonlProtocol.Methods.RemoveContentReplacement
                or JsonlProtocol.Methods.SetContentReplacementEnabled
                or JsonlProtocol.Methods.Install
                or JsonlProtocol.Methods.Uninstall
                or JsonlProtocol.Methods.DetectGameFolder
                or JsonlProtocol.Methods.ScanInstallations
                or JsonlProtocol.Methods.CreateStaging
                or JsonlProtocol.Methods.RebuildStaging
                or JsonlProtocol.Methods.RemoveStaging
                or JsonlProtocol.Methods.ValidateStaging
                or JsonlProtocol.Methods.RefreshStaging
                or JsonlProtocol.Methods.SaveSettings
                or JsonlProtocol.Methods.MarkInstalled
                or JsonlProtocol.Methods.MarkUninstalled
                or JsonlProtocol.Methods.LaunchGame;

        private void TrackInFlight(Task task)
        {
            _inFlightTasks.TryAdd(task, 0);
            _ = task.ContinueWith(completed =>
            {
                _inFlightTasks.TryRemove(completed, out _);
                if (completed.IsFaulted)
                    LogDiagnostic($"Background request failed: {completed.Exception?.GetBaseException().Message}");
            }, TaskScheduler.Default);
        }

        private async Task HandleLineAsync(string line)
        {
            JsonlRequest? request;
            try
            {
                request = JsonSerializer.Deserialize<JsonlRequest>(line, JsonlProtocol.SerializerOptions);
            }
            catch (JsonException ex)
            {
                await WriteResponseAsync(null, false, null, new JsonlError
                {
                    Code = JsonlProtocol.ErrorCodes.InvalidRequest,
                    Message = $"Invalid JSON: {ex.Message}"
                });
                return;
            }

            if (request == null)
            {
                await WriteResponseAsync(null, false, null, new JsonlError
                {
                    Code = JsonlProtocol.ErrorCodes.InvalidRequest,
                    Message = "Request payload is empty."
                });
                return;
            }

            if (string.IsNullOrWhiteSpace(request.RequestId))
            {
                await WriteResponseAsync(null, false, null, new JsonlError
                {
                    Code = JsonlProtocol.ErrorCodes.InvalidRequest,
                    Message = "requestId is required."
                });
                return;
            }

            if (string.IsNullOrWhiteSpace(request.Method))
            {
                await WriteResponseAsync(request.RequestId, false, null, new JsonlError
                {
                    Code = JsonlProtocol.ErrorCodes.InvalidRequest,
                    Message = "method is required."
                });
                return;
            }

            try
            {
                await DispatchAsync(request);
            }
            catch (Exception ex)
            {
                LogDiagnostic($"Unhandled error for {request.RequestId}/{request.Method}: {ex.Message}");
                await WriteResponseAsync(request.RequestId, false, null, new JsonlError
                {
                    Code = JsonlProtocol.ErrorCodes.InternalError,
                    Message = ex.Message
                });
            }
        }

        private async Task DispatchAsync(JsonlRequest request)
        {
            if (request.Params.ValueKind != JsonValueKind.Object
                && request.Params.ValueKind != JsonValueKind.Undefined)
            {
                await WriteInvalidParamsAsync(request.RequestId, "params must be a JSON object.");
                return;
            }

            switch (request.Method)
            {
                case JsonlProtocol.Methods.Shutdown:
                    _shutdownRequested = true;
                    CancelAllOperations();
                    await WriteResponseAsync(request.RequestId, true, new { shuttingDown = true }, null);
                    return;

                case JsonlProtocol.Methods.Cancel:
                    await HandleCancelAsync(request);
                    return;

                case JsonlProtocol.Methods.GetSettings:
                    await WriteResponseAsync(request.RequestId, true, _application.GetSettings(), null);
                    return;

                case JsonlProtocol.Methods.GetManagerLogDirectory:
                    await WriteResponseAsync(request.RequestId, true, _application.GetManagerLogDirectory(), null);
                    return;

                case JsonlProtocol.Methods.SaveSettings:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object)
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "saveSettings requires a params object.");
                        return;
                    }

                    var settings = request.Params.Deserialize<ApplicationSettingsDto>(JsonlProtocol.SerializerOptions);
                    if (settings == null)
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "saveSettings requires params.settings object.");
                        return;
                    }

                    try
                    {
                        _application.SaveSettings(settings);
                    }
                    catch (ArgumentException ex)
                    {
                        await WriteResponseAsync(request.RequestId, false, null, new JsonlError
                        {
                            Code = JsonlProtocol.ErrorCodes.ApplicationError,
                            Message = ex.Message
                        });
                        return;
                    }

                    await WriteResponseAsync(request.RequestId, true, new { saved = true }, null);
                    return;
                }

                case JsonlProtocol.Methods.ValidateFullscreenShortcut:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("shortcut", out var shortcutElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "validateFullscreenShortcut requires params.shortcut.");
                        return;
                    }

                    var shortcut = shortcutElement.GetString() ?? string.Empty;
                    await WriteResponseAsync(
                        request.RequestId,
                        true,
                        _application.ValidateFullscreenShortcut(shortcut),
                        null);
                    return;
                }

                case JsonlProtocol.Methods.GetApplicationMode:                    await WriteResponseAsync(request.RequestId, true, new
                    {
                        mode = _application.GetApplicationMode()
                    }, null);
                    return;

                case JsonlProtocol.Methods.GetPlatformInfo:
                    await WriteResponseAsync(request.RequestId, true, _application.GetPlatformInfo(), null);
                    return;

                case JsonlProtocol.Methods.DetectGameFolder:
                    await WriteResponseAsync(request.RequestId, true, _application.DetectGameFolder(), null);
                    return;

                case JsonlProtocol.Methods.GetGameFolderInfo:
                {
                    if (!request.Params.TryGetProperty("folderPath", out var folderPathElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "getGameFolderInfo requires params.folderPath.");
                        return;
                    }

                    var folderPath = folderPathElement.GetString();
                    if (string.IsNullOrWhiteSpace(folderPath))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "getGameFolderInfo requires params.folderPath.");
                        return;
                    }

                    await WriteResponseAsync(request.RequestId, true, _application.GetGameFolderInfo(folderPath), null);
                    return;
                }

                case JsonlProtocol.Methods.GetInstallations:
                    await WriteResponseAsync(request.RequestId, true, _application.GetInstallations(), null);
                    return;

                case JsonlProtocol.Methods.ScanInstallations:
                    await WriteResponseAsync(request.RequestId, true, _application.ScanInstallations(), null);
                    return;

                case JsonlProtocol.Methods.AddInstallation:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("folderPath", out var folderPathElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "addInstallation requires params.folderPath.");
                        return;
                    }

                    var folderPath = folderPathElement.GetString();
                    if (string.IsNullOrWhiteSpace(folderPath))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "params.folderPath must be a non-empty string.");
                        return;
                    }

                    var result = _application.AddInstallation(folderPath);
                    if (result.Success)
                    {
                        await WriteResponseAsync(request.RequestId, true, new { added = true }, null);
                        return;
                    }

                    await WriteResponseAsync(request.RequestId, false, null, new JsonlError
                    {
                        Code = JsonlProtocol.ErrorCodes.ApplicationError,
                        Message = result.ErrorMessage ?? "Installation could not be added."
                    });
                    return;
                }

                case JsonlProtocol.Methods.RemoveInstallation:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("installationId", out var idElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "removeInstallation requires params.installationId.");
                        return;
                    }

                    var installationId = idElement.GetString();
                    if (string.IsNullOrWhiteSpace(installationId))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "params.installationId must be a non-empty string.");
                        return;
                    }

                    var result = _application.RemoveInstallation(installationId);
                    if (result.Success)
                    {
                        await WriteResponseAsync(request.RequestId, true, new { removed = true }, null);
                        return;
                    }

                    await WriteResponseAsync(request.RequestId, false, null, new JsonlError
                    {
                        Code = JsonlProtocol.ErrorCodes.ApplicationError,
                        Message = result.ErrorMessage ?? "Installation could not be removed."
                    });
                    return;
                }

                case JsonlProtocol.Methods.SetActiveInstallation:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("installationId", out var idElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "setActiveInstallation requires params.installationId.");
                        return;
                    }

                    var installationId = idElement.GetString();
                    if (string.IsNullOrWhiteSpace(installationId))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "params.installationId must be a non-empty string.");
                        return;
                    }

                    var result = _application.SetActiveInstallation(installationId);
                    if (result.Success)
                    {
                        await WriteResponseAsync(request.RequestId, true, new { active = true }, null);
                        return;
                    }

                    await WriteResponseAsync(request.RequestId, false, null, new JsonlError
                    {
                        Code = JsonlProtocol.ErrorCodes.ApplicationError,
                        Message = result.ErrorMessage ?? "Installation could not be activated."
                    });
                    return;
                }

                case JsonlProtocol.Methods.ResolveGameFolderPath:
                    await WriteResponseAsync(request.RequestId, true, new
                    {
                        path = _application.ResolveGameFolderPath()
                    }, null);
                    return;

                case JsonlProtocol.Methods.IsGameInstalled:
                {
                    string? path = null;
                    if (request.Params.ValueKind == JsonValueKind.Object
                        && request.Params.TryGetProperty("gameFolderPath", out var pathElement))
                    {
                        path = pathElement.GetString();
                    }

                    await WriteResponseAsync(request.RequestId, true, new
                    {
                        installed = _application.IsGameInstalled(path),
                        markers = string.IsNullOrWhiteSpace(path)
                            ? null
                            : _application.DescribeInstallState(path)
                    }, null);
                    return;
                }

                case JsonlProtocol.Methods.HasRestorableBackup:
                {
                    string? path = null;
                    if (request.Params.ValueKind == JsonValueKind.Object
                        && request.Params.TryGetProperty("gameFolderPath", out var pathElement))
                    {
                        path = pathElement.GetString();
                    }

                    await WriteResponseAsync(request.RequestId, true, new
                    {
                        hasBackup = _application.HasRestorableBackup(path)
                    }, null);
                    return;
                }

                case JsonlProtocol.Methods.GetInstallState:
                {
                    string? path = null;
                    if (request.Params.ValueKind == JsonValueKind.Object
                        && request.Params.TryGetProperty("gameFolderPath", out var pathElement))
                    {
                        path = pathElement.GetString();
                    }

                    await WriteResponseAsync(request.RequestId, true, _application.GetInstallState(path), null);
                    return;
                }

                case JsonlProtocol.Methods.GetStagingProfiles:
                {
                    string? installationId = null;
                    if (request.Params.ValueKind == JsonValueKind.Object
                        && request.Params.TryGetProperty("installationId", out var installationElement))
                    {
                        installationId = installationElement.GetString();
                    }

                    await WriteResponseAsync(request.RequestId, true, _application.GetStagingProfiles(installationId), null);
                    return;
                }

                case JsonlProtocol.Methods.CanCreateStaging:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("installationId", out var canCreateId)
                        || string.IsNullOrWhiteSpace(canCreateId.GetString()))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "canCreateStaging requires params.installationId.");
                        return;
                    }

                    await WriteResponseAsync(
                        request.RequestId,
                        true,
                        _application.CanCreateStaging(canCreateId.GetString()!),
                        null);
                    return;
                }

                case JsonlProtocol.Methods.CreateStaging:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("installationId", out var createId)
                        || string.IsNullOrWhiteSpace(createId.GetString()))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "createStaging requires params.installationId.");
                        return;
                    }

                    string? stagingRoot = null;
                    if (request.Params.TryGetProperty("stagingRoot", out var rootElement))
                    {
                        stagingRoot = rootElement.GetString();
                    }

                    string? displayName = null;
                    if (request.Params.TryGetProperty("name", out var nameElement))
                    {
                        displayName = nameElement.GetString();
                    }

                    var profile = _application.CreateStaging(createId.GetString()!, stagingRoot, displayName);
                    await WriteResponseAsync(request.RequestId, true, profile, null);
                    return;
                }

                case JsonlProtocol.Methods.ValidateStaging:
                case JsonlProtocol.Methods.RefreshStaging:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("stagingId", out var stagingIdElement)
                        || string.IsNullOrWhiteSpace(stagingIdElement.GetString()))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "stagingId is required.");
                        return;
                    }

                    var id = stagingIdElement.GetString()!;
                    var result = request.Method == JsonlProtocol.Methods.RefreshStaging
                        ? _application.RefreshStaging(id)
                        : _application.ValidateStaging(
                            id,
                            request.Params.TryGetProperty("full", out var fullElement)
                            && fullElement.ValueKind == JsonValueKind.True);
                    await WriteResponseAsync(request.RequestId, true, result, null);
                    return;
                }

                case JsonlProtocol.Methods.RebuildStaging:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("stagingId", out var rebuildIdElement)
                        || string.IsNullOrWhiteSpace(rebuildIdElement.GetString()))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "rebuildStaging requires params.stagingId.");
                        return;
                    }

                    var rebuilt = _application.RebuildStaging(rebuildIdElement.GetString()!);
                    await WriteResponseAsync(request.RequestId, true, rebuilt, null);
                    return;
                }

                case JsonlProtocol.Methods.ResolveStagingFolder:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("stagingId", out var folderIdElement)
                        || string.IsNullOrWhiteSpace(folderIdElement.GetString()))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "resolveStagingFolder requires params.stagingId.");
                        return;
                    }

                    var folder = _application.ResolveStagingFolder(folderIdElement.GetString()!);
                    if (!folder.Success)
                    {
                        await WriteResponseAsync(request.RequestId, false, null, new JsonlError
                        {
                            Code = JsonlProtocol.ErrorCodes.ApplicationError,
                            Message = folder.ErrorMessage
                        });
                        return;
                    }

                    await WriteResponseAsync(request.RequestId, true, folder, null);
                    return;
                }

                case JsonlProtocol.Methods.RemoveStaging:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("stagingId", out var removeIdElement)
                        || string.IsNullOrWhiteSpace(removeIdElement.GetString()))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "removeStaging requires params.stagingId.");
                        return;
                    }

                    var confirmed = request.Params.TryGetProperty("confirmed", out var confirmedElement)
                                    && confirmedElement.ValueKind == JsonValueKind.True;
                    var preserveSaves = request.Params.TryGetProperty("preserveSaves", out var preserveElement)
                                        && preserveElement.ValueKind == JsonValueKind.True;

                    var removal = _application.RemoveStaging(removeIdElement.GetString()!, confirmed, preserveSaves);
                    if (removal.Success)
                    {
                        await WriteResponseAsync(request.RequestId, true, new { removed = true }, null);
                        return;
                    }

                    await WriteResponseAsync(request.RequestId, false, null, new JsonlError
                    {
                        Code = JsonlProtocol.ErrorCodes.ApplicationError,
                        Message = removal.ErrorMessage ?? "Staging could not be removed."
                    });
                    return;
                }

                case JsonlProtocol.Methods.GetMods:
                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var mods = await _application.GetModsAsync(ct);
                        return (object)mods;
                    });
                    return;

                case JsonlProtocol.Methods.SetModEnabled:
                {
                    if (!request.Params.TryGetProperty("fileName", out var fileNameElement)
                        || !request.Params.TryGetProperty("enabled", out var enabledElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "setModEnabled requires params.fileName and params.enabled.");
                        return;
                    }

                    var fileName = fileNameElement.GetString();
                    if (string.IsNullOrWhiteSpace(fileName))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "params.fileName must be a non-empty string.");
                        return;
                    }

                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var result = await _application.SetModEnabledAsync(fileName, enabledElement.GetBoolean(), ct);
                        return result;
                    });
                    return;
                }

                case JsonlProtocol.Methods.GetContentPatcherState:
                    await WriteResponseAsync(request.RequestId, true, _application.GetContentPatcherState(), null);
                    return;

                case JsonlProtocol.Methods.GetContentReplacements:
                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var replacements = await _application.GetContentReplacementsAsync(ct);
                        return (object)replacements;
                    });
                    return;

                case JsonlProtocol.Methods.GetAudioManagerState:
                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var state = await _application.GetAudioManagerStateAsync(ct);
                        return (object)state;
                    });
                    return;

                case JsonlProtocol.Methods.ImportAudioReplacement:
                {
                    if (!request.Params.TryGetProperty("cue", out var cueElement)
                        || !request.Params.TryGetProperty("sourceFilePath", out var sourceElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId,
                            "importAudioReplacement requires params.cue and params.sourceFilePath.");
                        return;
                    }
                    var cue = cueElement.GetString();
                    var sourceFilePath = sourceElement.GetString();
                    if (string.IsNullOrWhiteSpace(cue) || string.IsNullOrWhiteSpace(sourceFilePath))
                    {
                        await WriteInvalidParamsAsync(request.RequestId,
                            "params.cue and params.sourceFilePath must be non-empty strings.");
                        return;
                    }
                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var result = await _application.ImportAudioReplacementAsync(cue, sourceFilePath, ct);
                        return (object)result;
                    });
                    return;
                }

                case JsonlProtocol.Methods.RemoveAudioReplacement:
                {
                    if (!request.Params.TryGetProperty("cue", out var cueElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId,
                            "removeAudioReplacement requires params.cue.");
                        return;
                    }
                    var cue = cueElement.GetString();
                    if (string.IsNullOrWhiteSpace(cue))
                    {
                        await WriteInvalidParamsAsync(request.RequestId,
                            "params.cue must be a non-empty string.");
                        return;
                    }
                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var result = await _application.RemoveAudioReplacementAsync(cue, ct);
                        return (object)result;
                    });
                    return;
                }

                case JsonlProtocol.Methods.SetAudioReplacementGain:
                {
                    if (!request.Params.TryGetProperty("cue", out var cueElement)
                        || !request.Params.TryGetProperty("gainDb", out var gainElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId,
                            "setAudioReplacementGain requires params.cue and params.gainDb.");
                        return;
                    }
                    var cue = cueElement.GetString();
                    if (string.IsNullOrWhiteSpace(cue))
                    {
                        await WriteInvalidParamsAsync(request.RequestId,
                            "params.cue must be a non-empty string.");
                        return;
                    }
                    if (gainElement.ValueKind != JsonValueKind.Number || !gainElement.TryGetDouble(out double gainDb))
                    {
                        await WriteInvalidParamsAsync(request.RequestId,
                            "params.gainDb must be a number.");
                        return;
                    }
                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var result = await _application.SetAudioReplacementGainAsync(cue, gainDb, ct);
                        return (object)result;
                    });
                    return;
                }

                case JsonlProtocol.Methods.InspectAudioFile:
                {
                    if (!request.Params.TryGetProperty("sourceFilePath", out var sourceElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId,
                            "inspectAudioFile requires params.sourceFilePath.");
                        return;
                    }
                    var sourceFilePath = sourceElement.GetString();
                    if (string.IsNullOrWhiteSpace(sourceFilePath))
                    {
                        await WriteInvalidParamsAsync(request.RequestId,
                            "params.sourceFilePath must be a non-empty string.");
                        return;
                    }
                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var result = await _application.InspectAudioFileAsync(sourceFilePath, ct);
                        return (object)result;
                    });
                    return;
                }

                case JsonlProtocol.Methods.AddContentReplacement:
                {
                    if (!request.Params.TryGetProperty("target", out var targetElement)
                        || !request.Params.TryGetProperty("sourceFilePath", out var sourceElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "addContentReplacement requires params.target and params.sourceFilePath.");
                        return;
                    }

                    var target = targetElement.GetString();
                    var sourceFilePath = sourceElement.GetString();
                    if (string.IsNullOrWhiteSpace(target) || string.IsNullOrWhiteSpace(sourceFilePath))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "params.target and params.sourceFilePath must be non-empty strings.");
                        return;
                    }

                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var result = await _application.AddContentReplacementAsync(target, sourceFilePath, ct);
                        return (object)result;
                    });
                    return;
                }

                case JsonlProtocol.Methods.UpdateContentReplacement:
                {
                    if (request.Params.ValueKind != JsonValueKind.Object
                        || !request.Params.TryGetProperty("originalTarget", out var originalElement)
                        || !request.Params.TryGetProperty("target", out var targetElement)
                        || !request.Params.TryGetProperty("enabled", out var enabledElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "updateContentReplacement requires params.originalTarget, params.target and params.enabled.");
                        return;
                    }

                    var originalTarget = originalElement.GetString();
                    var target = targetElement.GetString();
                    if (string.IsNullOrWhiteSpace(originalTarget) || string.IsNullOrWhiteSpace(target))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "params.originalTarget and params.target must be non-empty strings.");
                        return;
                    }

                    string? sourceFilePath = null;
                    if (request.Params.TryGetProperty("sourceFilePath", out var sourceElement)
                        && sourceElement.ValueKind == JsonValueKind.String)
                    {
                        sourceFilePath = sourceElement.GetString();
                    }

                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var result = await _application.UpdateContentReplacementAsync(
                            originalTarget,
                            target,
                            string.IsNullOrWhiteSpace(sourceFilePath) ? null : sourceFilePath,
                            enabledElement.GetBoolean(),
                            ct);
                        return (object)result;
                    });
                    return;
                }

                case JsonlProtocol.Methods.RemoveContentReplacement:
                {
                    if (!request.Params.TryGetProperty("target", out var targetElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "removeContentReplacement requires params.target.");
                        return;
                    }

                    var target = targetElement.GetString();
                    if (string.IsNullOrWhiteSpace(target))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "params.target must be a non-empty string.");
                        return;
                    }

                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var result = await _application.RemoveContentReplacementAsync(target, ct);
                        return (object)result;
                    });
                    return;
                }

                case JsonlProtocol.Methods.SetContentReplacementEnabled:
                {
                    if (!request.Params.TryGetProperty("target", out var targetElement)
                        || !request.Params.TryGetProperty("enabled", out var enabledElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "setContentReplacementEnabled requires params.target and params.enabled.");
                        return;
                    }

                    var target = targetElement.GetString();
                    if (string.IsNullOrWhiteSpace(target))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "params.target must be a non-empty string.");
                        return;
                    }

                    await RunCancellableAsync(request.RequestId, async ct =>
                    {
                        var result = await _application.SetContentReplacementEnabledAsync(target, enabledElement.GetBoolean(), ct);
                        return (object)result;
                    });
                    return;
                }

                case JsonlProtocol.Methods.Install:
                {
                    var gameInfo = request.Params.Deserialize<GameFolderDto>(JsonlProtocol.SerializerOptions);
                    if (gameInfo == null)
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "install requires params with game folder fields.");
                        return;
                    }

                    await RunCancellableWithProgressAsync(request.RequestId, (progress, ct) =>
                        _application.InstallAsync(gameInfo, progress, ct));
                    return;
                }

                case JsonlProtocol.Methods.Uninstall:
                {
                    string? path = null;
                    if (request.Params.ValueKind == JsonValueKind.Object
                        && request.Params.TryGetProperty("gameFolderPath", out var pathElement))
                    {
                        path = pathElement.GetString();
                    }

                    await RunCancellableWithProgressAsync(request.RequestId, (progress, ct) =>
                        _application.UninstallAsync(path, progress, ct));
                    return;
                }

                case JsonlProtocol.Methods.LaunchGame:
                {
                    var result = _application.LaunchGame();
                    if (result.Success)
                    {
                        await WriteResponseAsync(request.RequestId, true, result, null);
                        return;
                    }

                    var code = string.IsNullOrWhiteSpace(result.ErrorCode)
                        ? JsonlProtocol.ErrorCodes.ApplicationError
                        : result.ErrorCode!;
                    var parameters = result.ErrorParams?.ToDictionary(pair => pair.Key, pair => pair.Value);
                    LogDiagnostic($"launchGame failed code={code}: {result.ErrorMessage}");
                    string? detail = null;
                    parameters?.TryGetValue("detail", out detail);
                    await WriteResponseAsync(request.RequestId, false, result, new JsonlError
                    {
                        Code = code,
                        Message = result.ErrorMessage ?? "Launch failed.",
                        Params = parameters,
                        Details = detail
                    });
                    return;
                }

                case JsonlProtocol.Methods.MarkInstalled:
                {
                    if (!request.Params.TryGetProperty("gameFolderPath", out var folderPathElement)
                        || !request.Params.TryGetProperty("gameVersion", out var versionElement))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "markInstalled requires params.gameFolderPath and params.gameVersion.");
                        return;
                    }

                    var gameFolderPath = folderPathElement.GetString();
                    if (string.IsNullOrWhiteSpace(gameFolderPath))
                    {
                        await WriteInvalidParamsAsync(request.RequestId, "params.gameFolderPath must be a non-empty string.");
                        return;
                    }

                    _application.MarkInstalled(gameFolderPath, versionElement.GetString() ?? string.Empty);
                    await WriteResponseAsync(request.RequestId, true, new { marked = true }, null);
                    return;
                }

                case JsonlProtocol.Methods.MarkUninstalled:
                {
                    string? path = null;
                    if (request.Params.ValueKind == JsonValueKind.Object
                        && request.Params.TryGetProperty("gameFolderPath", out var pathElement))
                    {
                        path = pathElement.GetString();
                    }

                    _application.MarkUninstalled(path);
                    await WriteResponseAsync(request.RequestId, true, new { marked = true }, null);
                    return;
                }

                default:
                    await WriteResponseAsync(request.RequestId, false, null, new JsonlError
                    {
                        Code = JsonlProtocol.ErrorCodes.UnknownMethod,
                        Message = $"Unknown method '{request.Method}'."
                    });
                    return;
            }
        }

        private async Task HandleCancelAsync(JsonlRequest request)
        {
            if (!request.Params.TryGetProperty("targetRequestId", out var targetElement))
            {
                await WriteInvalidParamsAsync(request.RequestId, "cancel requires params.targetRequestId.");
                return;
            }

            var targetRequestId = targetElement.GetString();
            if (string.IsNullOrWhiteSpace(targetRequestId))
            {
                await WriteInvalidParamsAsync(request.RequestId, "params.targetRequestId must be a non-empty string.");
                return;
            }

            if (_operations.TryGetValue(targetRequestId, out var cts))
            {
                try
                {
                    cts.Cancel();
                }
                catch (ObjectDisposedException)
                {
                    // Operation finished between lookup and cancel.
                }
                await WriteResponseAsync(request.RequestId, true, new { cancelRequested = true, targetRequestId }, null);
                return;
            }

            await WriteResponseAsync(request.RequestId, false, null, new JsonlError
            {
                Code = JsonlProtocol.ErrorCodes.NotFound,
                Message = $"No in-flight operation found for requestId '{targetRequestId}'."
            });
        }

        private async Task RunCancellableAsync(string requestId, Func<CancellationToken, Task<object>> action)
        {
            using var operationCts = new CancellationTokenSource();
            if (!_operations.TryAdd(requestId, operationCts))
            {
                await WriteResponseAsync(requestId, false, null, new JsonlError
                {
                    Code = JsonlProtocol.ErrorCodes.InvalidRequest,
                    Message = $"Operation already in flight for requestId '{requestId}'."
                });
                return;
            }

            try
            {
                var result = await action(operationCts.Token);
                await WriteResponseAsync(requestId, true, result, null);
            }
            catch (OperationCanceledException)
            {
                await WriteResponseAsync(requestId, false, null, new JsonlError
                {
                    Code = JsonlProtocol.ErrorCodes.Cancelled,
                    Message = "Operation was cancelled."
                });
            }
            finally
            {
                _operations.TryRemove(requestId, out _);
            }
        }

        private async Task RunCancellableWithProgressAsync(
            string requestId,
            Func<IProgress<InstallationProgressDto>, CancellationToken, Task<InstallationResultDto>> action)
        {
            using var operationCts = new CancellationTokenSource();
            if (!_operations.TryAdd(requestId, operationCts))
            {
                await WriteResponseAsync(requestId, false, null, new JsonlError
                {
                    Code = JsonlProtocol.ErrorCodes.InvalidRequest,
                    Message = $"Operation already in flight for requestId '{requestId}'."
                });
                return;
            }

            var acceptProgress = true;
            var progress = new Progress<InstallationProgressDto>(update =>
            {
                if (!acceptProgress)
                    return;

                _ = WriteProgressUpdateAsync(requestId, update);
            });

            try
            {
                var result = await action(progress, operationCts.Token);
                acceptProgress = false;
                await WriteResponseAsync(requestId, result.Success, result, result.Success
                    ? null
                    : new JsonlError
                    {
                        Code = string.IsNullOrWhiteSpace(result.ErrorCode)
                            ? JsonlProtocol.ErrorCodes.ApplicationError
                            : result.ErrorCode!,
                        Message = result.ErrorMessage ?? result.Message,
                        Params = result.ErrorParams,
                        Details = result.Details
                    });
            }
            catch (OperationCanceledException)
            {
                acceptProgress = false;
                await WriteResponseAsync(requestId, false, null, new JsonlError
                {
                    Code = JsonlProtocol.ErrorCodes.Cancelled,
                    Message = "Operation was cancelled."
                });
            }
            finally
            {
                acceptProgress = false;
                _operations.TryRemove(requestId, out _);
            }
        }

        private async Task WriteProgressUpdateAsync(string requestId, InstallationProgressDto update)
        {
            try
            {
                await WriteStdoutAsync(new JsonlProgressMessage
                {
                    RequestId = requestId,
                    Progress = update
                });
            }
            catch (Exception ex)
            {
                LogDiagnostic($"Progress write failed for {requestId}: {ex.Message}");
            }
        }

        private async Task WriteInvalidParamsAsync(string requestId, string message) =>
            await WriteResponseAsync(requestId, false, null, new JsonlError
            {
                Code = JsonlProtocol.ErrorCodes.InvalidRequest,
                Message = message
            });

        private async Task WriteResponseAsync(
            string? requestId,
            bool success,
            object? result,
            JsonlError? error)
        {
            await WriteStdoutAsync(new JsonlResponse
            {
                RequestId = requestId,
                Success = success,
                Result = result,
                Error = error
            });
        }

        private async Task WriteStdoutAsync(object message)
        {
            var json = JsonSerializer.Serialize(message, JsonlProtocol.SerializerOptions);
            await _stdoutLock.WaitAsync();
            try
            {
                await Console.Out.WriteLineAsync(json);
                await Console.Out.FlushAsync();
            }
            finally
            {
                _stdoutLock.Release();
            }
        }

        private void CancelAllOperations()
        {
            foreach (var entry in _operations)
            {
                try
                {
                    entry.Value.Cancel();
                }
                catch (ObjectDisposedException)
                {
                }
            }
        }

        private async Task WaitForOperationsAsync()
        {
            var deadline = Environment.TickCount64 + 5000;
            while (!_operations.IsEmpty || !_inFlightTasks.IsEmpty)
            {
                if (Environment.TickCount64 >= deadline)
                {
                    LogDiagnostic("Shutdown grace period elapsed with operations still in flight; exiting.");
                    return;
                }
                await Task.Delay(50);
            }
        }

        private static void LogDiagnostic(string message) =>
            Console.Error.WriteLine($"[asher-host] {message}");

        public static async Task<int> RunFromHostAsync()
        {
            try
            {
                var host = AsherServiceHost.Create();
                using var cts = new CancellationTokenSource();
                Console.CancelKeyPress += (_, e) =>
                {
                    e.Cancel = true;
                    cts.Cancel();
                };

                var session = new JsonlHostSession(host.Application);
                await session.RunAsync(cts.Token);
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[asher-host] fatal: {ex.Message}");
                return 2;
            }
        }
    }
}


