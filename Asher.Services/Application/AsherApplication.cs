using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Shortcuts;
using Asher.Services.Application.Contracts;
using Asher.Services.Hosting;
using Asher.Services.Implementations;
using Asher.Services.Installations;

namespace Asher.Services.Application
{
    public sealed class AsherApplication : IAsherApplication
    {
        private static readonly IProgress<InstallationProgress> NoProgress =
            new Progress<InstallationProgress>(_ => { });

        private readonly ApplicationServices _services;

        public AsherApplication(ApplicationServices services)
        {
            _services = services;
        }

        public ApplicationSettingsDto GetSettings() =>
            ApplicationContractMapper.ToDto(_services.Settings.Load());

        public OperationResult SaveSettings(ApplicationSettingsDto settings)
        {
            if (!_services.OperationGate.TryEnter())
                return OperationResult.Failed("Another operation is already running.", "operation_in_progress");

            try
            {
                var current = _services.Settings.Load();
                var next = ApplicationContractMapper.ToCore(settings);
                next.Installations = current.Installations;
                next.ActiveInstallationId = current.ActiveInstallationId;
                // Staging profiles and pending complete-uninstall operations are owned by their
                // services, not by this settings DTO. Dropping them would orphan on-disk state.
                next.StagingProfiles = current.StagingProfiles;
                next.PendingUninstalls = current.PendingUninstalls;

                var shortcut = ShortcutPolicy.Validate(next.FullscreenShortcut);
                if (!shortcut.IsValid)
                {
                    if (string.IsNullOrWhiteSpace(next.FullscreenShortcut) || !next.FullscreenShortcutEnabled)
                        next.FullscreenShortcut = ShortcutPolicy.DefaultShortcut;
                    else
                        throw new ArgumentException(shortcut.Reason);
                }
                else
                    next.FullscreenShortcut = shortcut.Normalized;

                // The active installation is owned by the catalog. Legacy GameFolderPath is an output
                // mirror only, so a stale renderer draft can never re-activate or re-add an entry.
                next.GameFolderPath = current.GameFolderPath;

                _services.Settings.Save(
                    next,
                    writeGameplayConfig: GameplayConfigWriter.HasGameplayChanges(current, next));
                return OperationResult.Succeeded();
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        public ShortcutValidationDto ValidateFullscreenShortcut(string shortcut)
        {
            var result = ShortcutPolicy.Validate(shortcut);
            return new ShortcutValidationDto
            {
                IsValid = result.IsValid,
                Normalized = result.Normalized,
                Code = result.Code,
                Reason = result.Reason
            };
        }

        public ApplicationMode GetApplicationMode() =>
            _services.Installations.HasAnyUsableInstallation()
                ? ApplicationMode.Manager
                : ApplicationMode.InstallWizard;

        public PlatformInfoDto GetPlatformInfo() =>
            ApplicationContractMapper.ToDto(_services.Platform.Info);

        public GameFolderDto DetectGameFolder() =>
            ApplicationContractMapper.ToDto(_services.GameFolders.DetectGameFolder());

        public GameFolderDto GetGameFolderInfo(string folderPath) =>
            ApplicationContractMapper.ToDto(_services.GameFolders.GetInfo(folderPath));

        public string? ResolveGameFolderPath() => _services.Launch.ResolveGameFolderPath();

        public IReadOnlyList<GameInstallationDto> GetInstallations() =>
            _services.Installations.GetInstallations()
                .Select(ApplicationContractMapper.ToDto)
                .ToList();

        public IReadOnlyList<GameInstallationDto> ScanInstallations() =>
            _services.Installations.ScanInstallations()
                .Select(ApplicationContractMapper.ToDto)
                .ToList();

        public OperationResult AddInstallation(string folderPath) =>
            _services.Installations.AddInstallation(folderPath);

        public OperationResult RemoveInstallation(string installationId) =>
            _services.Installations.RemoveInstallation(installationId);

        public OperationResult SetActiveInstallation(string installationId) =>
            _services.Installations.SetActiveInstallation(installationId);

        public IReadOnlyList<StagingProfileDto> GetStagingProfiles(string? installationId = null) =>
            _services.Staging.GetProfiles(installationId)
                .Select(ApplicationContractMapper.ToDto)
                .ToList();

        public StagingEligibilityDto CanCreateStaging(string installationId) =>
            ApplicationContractMapper.ToDto(_services.Staging.CanCreate(installationId));

        public StagingProfileDto CreateStaging(
            string installationId,
            string? stagingRoot = null,
            string? displayName = null) =>
            ApplicationContractMapper.ToDto(_services.Staging.Create(installationId, stagingRoot, displayName));

        public StagingProfileDto RebuildStaging(string stagingId) =>
            ApplicationContractMapper.ToDto(_services.Staging.Rebuild(stagingId));

        public StagingValidationDto ValidateStaging(string stagingId, bool full = false) =>
            ApplicationContractMapper.ToDto(_services.Staging.Validate(stagingId, full));

        public StagingFolderDto ResolveStagingFolder(string stagingId)
        {
            string path;
            var result = _services.Staging.ResolveFolder(stagingId, out path);
            return ApplicationContractMapper.ToDto(result.Success, path, result.ErrorMessage ?? string.Empty);
        }

        public StagingValidationDto RefreshStaging(string stagingId) =>
            ApplicationContractMapper.ToDto(_services.Staging.Refresh(stagingId));

        public OperationResult RemoveStaging(string stagingId, bool confirmed, bool preserveSaves) =>
            _services.Staging.Remove(stagingId, confirmed, preserveSaves);

        private GameInstallationInfo? GetActiveInstallation() =>
            _services.Installations.GetActiveInstallation();

        private string? GetActiveInstallationPath() =>
            GetActiveInstallation()?.Installation.Path;

        public ManagerLogDirectoryDto GetManagerLogDirectory()
        {
            var gameFolder = GetActiveInstallationPath() ?? _services.Settings.Load().GameFolderPath?.Trim();
            if (string.IsNullOrWhiteSpace(gameFolder)
                || !Directory.Exists(gameFolder)
                || !_services.Installation.IsInstalled(gameFolder))
            {
                return new ManagerLogDirectoryDto();
            }

            return new ManagerLogDirectoryDto
            {
                GameFolderPath = gameFolder,
                LogsDirectory = AsherPaths.GetLogsFolderPath(gameFolder)
            };
        }

        public bool IsGameInstalled(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            return !string.IsNullOrWhiteSpace(path) && _services.Installation.IsInstalled(path);
        }

        public bool HasRestorableBackup(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            return !string.IsNullOrWhiteSpace(path)
                   && _services.Installation.HasRestorableBackup(path);
        }

        public string DescribeInstallState(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            return string.IsNullOrWhiteSpace(path)
                ? "Nenhum caminho de jogo configurado."
                : _services.Installation.DescribeInstallState(path);
        }

        public InstallStateDto GetInstallState(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(path))
                return ApplicationContractMapper.ToDto(new InstallStateInfo());

            return ApplicationContractMapper.ToDto(_services.Installation.GetInstallState(path));
        }

        public async Task<IReadOnlyList<ManagedModDto>> GetModsAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mods = await _services.Patches.GetModsAsync();
            return mods.Select(ApplicationContractMapper.ToDto).ToList();
        }

        public async Task<OperationResult> SetModEnabledAsync(
            string modFileName,
            bool enabled,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.Patches.SetModEnabledAsync(modFileName, enabled))
                return OperationResult.Succeeded();

            return OperationResult.Failed($"Failed to set mod '{modFileName}' enabled={enabled}.");
        }

        public ContentPatcherStateDto GetContentPatcherState() =>
            _services.ContentPatcher.GetState();

        public async Task<IReadOnlyList<ContentReplacementDto>> GetContentReplacementsAsync(
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var replacements = await _services.ContentPatcher.GetReplacementsAsync();
            return replacements.Select(ToDto).ToList();
        }

        public async Task<OperationResult> AddContentReplacementAsync(
            string target,
            string sourceFilePath,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.ContentPatcher.AddReplacementAsync(target, sourceFilePath))
                return OperationResult.Succeeded();

            return OperationResult.Failed($"Failed to add content replacement for '{target}'.");
        }

        public async Task<OperationResult> UpdateContentReplacementAsync(
            string originalTarget,
            string target,
            string? sourceFilePath,
            bool enabled,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.ContentPatcher.UpdateReplacementAsync(
                    originalTarget,
                    target,
                    sourceFilePath,
                    enabled))
            {
                return OperationResult.Succeeded();
            }

            return OperationResult.Failed($"Failed to update content replacement for '{originalTarget}'.");
        }

        public async Task<OperationResult> RemoveContentReplacementAsync(
            string target,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.ContentPatcher.RemoveReplacementAsync(target))
                return OperationResult.Succeeded();

            return OperationResult.Failed($"Failed to remove content replacement for '{target}'.");
        }

        public async Task<OperationResult> SetContentReplacementEnabledAsync(
            string target,
            bool enabled,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.ContentPatcher.SetReplacementEnabledAsync(target, enabled))
                return OperationResult.Succeeded();

            return OperationResult.Failed($"Failed to set content replacement '{target}' enabled={enabled}.");
        }

        public Task<MusicReplacerStateDto> GetMusicReplacerStateAsync(
            CancellationToken cancellationToken = default) =>
            _services.MusicReplacer.GetStateAsync(cancellationToken);

        public Task<MusicReplacerResultDto> ImportMusicReplacementAsync(
            string cue,
            string sourceFilePath,
            CancellationToken cancellationToken = default) =>
            _services.MusicReplacer.ImportAsync(cue, sourceFilePath, cancellationToken);

        public Task<MusicReplacerResultDto> RemoveMusicReplacementAsync(
            string cue,
            CancellationToken cancellationToken = default) =>
            _services.MusicReplacer.RemoveAsync(cue, cancellationToken);

        public Task<MusicReplacerResultDto> SetMusicReplacementGainAsync(
            string cue,
            double gainDb,
            CancellationToken cancellationToken = default) =>
            _services.MusicReplacer.SetGainAsync(cue, gainDb, cancellationToken);

        public Task<MusicReplacerFileInfoDto> InspectMusicFileAsync(
            string sourceFilePath,
            CancellationToken cancellationToken = default) =>
            _services.MusicReplacer.InspectAsync(sourceFilePath, cancellationToken);

        public async Task<InstallationResultDto> InstallAsync(
            GameFolderDto gameInfo,
            IProgress<InstallationProgressDto>? progress = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_services.OperationGate.TryEnter())
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "Another installation operation is already running.",
                    ErrorCode = "operation_in_progress"
                };
            }

            try
            {
                var result = await _services.Installation.InstallAsync(
                    ApplicationContractMapper.ToCore(gameInfo),
                    CreateProgress(progress),
                    cancellationToken);
                var dto = ApplicationContractMapper.ToDto(result);
                return result.Success
                    ? dto
                    : WithError(dto, "install_failed");
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        public async Task<InstallationResultDto> UninstallAsync(
            string? gameFolderPath = null,
            IProgress<InstallationProgressDto>? progress = null,
            CancellationToken cancellationToken = default,
            bool complete = false,
            string? installationId = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!complete)
                return await UninstallSafelyAsync(gameFolderPath, progress, cancellationToken);

            if (!_services.OperationGate.TryEnter())
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "Another installation operation is already running.",
                    ErrorCode = "operation_in_progress"
                };
            }

            try
            {
                var settings = _services.Settings.Load();
                var comparer = Asher.Core.Installations.InstallationCatalog.GetComparer(
                    Asher.Core.Platform.PlatformInfo.Current.Kind);
                GameInstallation? installation = null;
                string targetPath;

                if (!string.IsNullOrWhiteSpace(installationId))
                {
                    installation = settings.Installations.FirstOrDefault(
                        i => string.Equals(i.Id, installationId, StringComparison.Ordinal));
                    if (installation == null)
                    {
                        return new InstallationResultDto
                        {
                            Success = false,
                            Message = "Installation not found.",
                            ErrorCode = "installation_not_found",
                            InstallationId = installationId
                        };
                    }

                    if (!string.IsNullOrWhiteSpace(gameFolderPath)
                        && !Asher.Core.Installations.InstallationCatalog.PathsEqual(
                            installation.Path,
                            gameFolderPath,
                            comparer))
                    {
                        return new InstallationResultDto
                        {
                            Success = false,
                            Message = "The requested folder does not match the captured installation.",
                            ErrorCode = "installation_mismatch",
                            InstallationId = installationId,
                            GameFolderPath = gameFolderPath
                        };
                    }

                    targetPath = installation.Path;
                }
                else
                {
                    targetPath = gameFolderPath
                                 ?? GetActiveInstallationPath()
                                 ?? ResolveGameFolderPath()
                                 ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(targetPath))
                    {
                        return new InstallationResultDto
                        {
                            Success = false,
                            Message = "No game folder path is configured.",
                            ErrorCode = "game_not_configured"
                        };
                    }

                    installation = Asher.Core.Installations.InstallationCatalog.FindByPath(settings, targetPath);
                    targetPath = installation?.Path
                                 ?? Asher.Core.Installations.InstallationCatalog.NormalizePath(targetPath);
                }

                var targetId = installation?.Id
                               ?? Asher.Core.Installations.InstallationCatalog.CreatePathId(targetPath);
                if (installation == null && !Directory.Exists(targetPath))
                {
                    return new InstallationResultDto
                    {
                        Success = false,
                        Message = "The game folder does not exist.",
                        ErrorCode = "installation_not_found",
                        InstallationId = targetId,
                        GameFolderPath = targetPath
                    };
                }

                var existing = settings.PendingUninstalls?.FirstOrDefault(
                    p => string.Equals(p.InstallationId, targetId, StringComparison.Ordinal) && p.CanRetry);
                if (existing != null)
                {
                    return BuildFailureDto(
                        existing,
                        string.IsNullOrWhiteSpace(existing.FailedStage) ? "pending" : existing.FailedStage,
                        existing.LastError,
                        existing.RemovedItems?.ToList() ?? new List<string>(),
                        existing.RemainingItems?.ToList() ?? new List<string>(),
                        "uninstall_pending");
                }

                var now = DateTime.UtcNow;
                var pending = new PendingCompleteUninstall
                {
                    OperationId = "uninst-" + Guid.NewGuid().ToString("N"),
                    InstallationId = targetId,
                    GameFolderPath = targetPath,
                    DisplayName = string.IsNullOrWhiteSpace(installation?.DisplayName)
                        ? Path.GetFileName(targetPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                        : installation!.DisplayName,
                    State = "uninstalling",
                    StartedAtUtc = now,
                    UpdatedAtUtc = now,
                    CanRetry = true
                };

                settings.PendingUninstalls ??= new List<PendingCompleteUninstall>();
                settings.PendingUninstalls.Add(pending);
                _services.Settings.Save(settings, writeGameplayConfig: false);

                var snapshot = SnapshotPending(pending);
                return await RunCompleteUninstallAsync(snapshot, progress, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "Complete uninstallation failed: " + ex.Message,
                    Details = ex.Message,
                    ErrorMessage = ex.Message,
                    ErrorCode = "cleanup_failed",
                    InstallationId = installationId ?? string.Empty,
                    GameFolderPath = gameFolderPath ?? string.Empty
                };
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        private async Task<InstallationResultDto> UninstallSafelyAsync(
            string? gameFolderPath,
            IProgress<InstallationProgressDto>? progress,
            CancellationToken cancellationToken)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "No game folder path is configured.",
                    ErrorCode = "game_not_configured"
                };
            }

            if (!_services.OperationGate.TryEnter())
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "Another installation operation is already running.",
                    ErrorCode = "operation_in_progress"
                };
            }

            try
            {
                var result = await _services.Installation.UninstallAsync(
                    path,
                    CreateProgress(progress),
                    cancellationToken);
                if (result.Success)
                    _services.Installations.MarkUninstalled(path);

                var dto = ApplicationContractMapper.ToDto(result);
                return result.Success ? dto : WithError(dto, "restore_failed");
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        public IReadOnlyList<PendingUninstallDto> GetPendingUninstalls()
        {
            var entered = _services.OperationGate.TryEnter();
            try
            {
                var settings = _services.Settings.Load();
                if (entered && settings.PendingUninstalls != null)
                {
                    var interrupted = settings.PendingUninstalls
                        .Where(p => string.Equals(p.State, "uninstalling", StringComparison.Ordinal))
                        .ToList();
                    if (interrupted.Count > 0)
                    {
                        var now = DateTime.UtcNow;
                        foreach (var pending in interrupted)
                        {
                            pending.State = "cleanup_failed";
                            pending.FailedStage = string.IsNullOrWhiteSpace(pending.FailedStage)
                                ? "interrupted"
                                : pending.FailedStage;
                            pending.LastError = string.IsNullOrWhiteSpace(pending.LastError)
                                ? "The previous uninstall operation was interrupted before completion."
                                : pending.LastError;
                            pending.CanRetry = true;
                            pending.UpdatedAtUtc = now;
                        }
                        _services.Settings.Save(settings, writeGameplayConfig: false);
                    }
                }

                return (settings.PendingUninstalls ?? new List<PendingCompleteUninstall>())
                    .Select(ApplicationContractMapper.ToDto)
                    .ToList();
            }
            finally
            {
                if (entered)
                    _services.OperationGate.Exit();
            }
        }

        public async Task<InstallationResultDto> RetryCompleteUninstallAsync(
            string operationId,
            IProgress<InstallationProgressDto>? progress = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(operationId))
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "An uninstall operation id is required.",
                    ErrorCode = "invalid_operation_id"
                };
            }

            if (!_services.OperationGate.TryEnter())
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "Another installation operation is already running.",
                    ErrorCode = "operation_in_progress",
                    OperationId = operationId
                };
            }

            try
            {
                var settings = _services.Settings.Load();
                var pending = settings.PendingUninstalls?.FirstOrDefault(
                    p => string.Equals(p.OperationId, operationId, StringComparison.Ordinal));
                if (pending == null)
                {
                    return new InstallationResultDto
                    {
                        Success = false,
                        Message = "Pending complete uninstall operation was not found.",
                        ErrorCode = "uninstall_operation_not_found",
                        OperationId = operationId
                    };
                }

                if (!pending.CanRetry)
                {
                    return new InstallationResultDto
                    {
                        Success = false,
                        Message = "This complete uninstall operation cannot be retried.",
                        ErrorCode = "uninstall_not_retryable",
                        OperationId = operationId,
                        InstallationId = pending.InstallationId,
                        GameFolderPath = pending.GameFolderPath
                    };
                }

                var snapshot = SnapshotPending(pending);
                return await RunCompleteUninstallAsync(snapshot, progress, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "Complete uninstallation retry failed: " + ex.Message,
                    Details = ex.Message,
                    ErrorMessage = ex.Message,
                    ErrorCode = "cleanup_failed",
                    OperationId = operationId
                };
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        private async Task<InstallationResultDto> RunCompleteUninstallAsync(
            PendingCompleteUninstall pending,
            IProgress<InstallationProgressDto>? progress,
            CancellationToken cancellationToken)
        {
            var removed = pending.RemovedItems?.ToList() ?? new List<string>();
            var currentStage = "game_restore";
            progress?.Report(new InstallationProgressDto
            {
                Percentage = 15,
                Code = "uninstall.launcher.removing",
                Message = "Removing Asher from the selected installation...",
                Details = pending.GameFolderPath
            });

            try
            {
                UpdatePending(pending.OperationId, p =>
                {
                    p.State = "uninstalling";
                    p.FailedStage = string.Empty;
                    p.LastError = string.Empty;
                    p.RemainingItems = new List<string>();
                });

                InstallationResult gameResult;
                try
                {
                    gameResult = await _services.Installation.UninstallCompletelyAsync(
                        pending.GameFolderPath,
                        CreateProgress(progress),
                        cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    MarkPendingFailed(pending, "cancelled", "Uninstallation was cancelled.", removed,
                        new[] { pending.GameFolderPath });
                    throw;
                }

                if (!gameResult.Success)
                {
                    var remaining = new List<string> { pending.GameFolderPath };
                    if (!string.IsNullOrWhiteSpace(gameResult.Details))
                        remaining.Add(gameResult.Details);
                    var error = gameResult.Error?.Message ?? gameResult.Message;
                    MarkPendingFailed(pending, currentStage, error, removed, remaining);
                    return BuildFailureDto(pending, currentStage, error, removed, remaining, "cleanup_failed");
                }

                removed.Add(pending.GameFolderPath + " (game executable restored and installation artifacts removed)");
                UpdatePending(pending.OperationId, p =>
                {
                    p.RemovedItems = removed.ToList();
                    p.RemainingItems = new List<string>();
                });

                currentStage = "staging_profiles";
                progress?.Report(new InstallationProgressDto
                {
                    Percentage = 75,
                    Code = "uninstall.cleanup.staging",
                    Message = "Removing staging profiles for the selected installation...",
                    Details = pending.DisplayName
                });

                var settings = _services.Settings.Load();
                var comparer = Asher.Core.Installations.InstallationCatalog.GetComparer(
                    Asher.Core.Platform.PlatformInfo.Current.Kind);
                var profiles = (settings.StagingProfiles ?? new List<StagingProfile>())
                    .Where(p => string.Equals(p.SourceInstallationId, pending.InstallationId, StringComparison.Ordinal)
                                || Asher.Core.Installations.InstallationCatalog.PathsEqual(
                                    p.SourcePath,
                                    pending.GameFolderPath,
                                    comparer))
                    .ToList();
                var stagingReport = ApplicationDataCleanup.CleanStagingProfiles(profiles);
                if (!stagingReport.Success)
                {
                    var remaining = stagingReport.FailedPaths.ToList();
                    var error = stagingReport.DescribeFailures();
                    MarkPendingFailed(pending, currentStage, error, removed, remaining);
                    return BuildFailureDto(pending, currentStage, error, removed, remaining, "cleanup_failed");
                }

                if (stagingReport.RemovedPaths.Count > 0)
                    removed.AddRange(stagingReport.RemovedPaths);
                UpdatePending(pending.OperationId, p =>
                {
                    p.RemovedItems = removed.ToList();
                    p.RemainingItems = new List<string>();
                });

                settings = _services.Settings.Load();
                var hasOtherInstallations = settings.Installations.Any(
                    i => !string.Equals(i.Id, pending.InstallationId, StringComparison.Ordinal));

                if (!hasOtherInstallations)
                {
                    currentStage = "global_cleanup";
                    progress?.Report(new InstallationProgressDto
                    {
                        Percentage = 90,
                        Code = "uninstall.cleanup.global",
                        Message = "Removing shared Asher data after confirming no other installations remain...",
                        Details = pending.DisplayName
                    });

                    var remainingProfiles = settings.StagingProfiles?.ToList() ?? new List<StagingProfile>();
                    var globalReport = ApplicationDataCleanup.CleanAll(remainingProfiles);
                    if (!globalReport.Success)
                    {
                        var remaining = globalReport.FailedPaths.ToList();
                        var error = globalReport.DescribeFailures();
                        MarkPendingFailed(pending, currentStage, error, removed, remaining);
                        return BuildFailureDto(pending, currentStage, error, removed, remaining, "cleanup_failed");
                    }

                    if (globalReport.RemovedPaths.Count > 0)
                        removed.AddRange(globalReport.RemovedPaths);

                    return BuildSuccessDto(
                        pending,
                        "Asher and all installation data were removed successfully.",
                        CombineDetails(gameResult.Details, globalReport.Describe()),
                        removed);
                }

                currentStage = "catalog_update";
                var removal = _services.Installations.RemoveInstallationForCleanup(pending.InstallationId, out _);
                if (!removal.Success)
                {
                    var error = removal.ErrorMessage ?? "The installation registration could not be removed.";
                    MarkPendingFailed(pending, currentStage, error, removed, new[] { "catalog registration" });
                    return BuildFailureDto(pending, currentStage, error, removed, new[] { "catalog registration" }, "cleanup_failed");
                }

                return BuildSuccessDto(
                    pending,
                    "Asher and all installation data were removed successfully.",
                    CombineDetails(gameResult.Details, stagingReport.Describe()),
                    removed);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var error = ex.GetType().Name + ": " + ex.Message;
                var remaining = new List<string> { pending.GameFolderPath };
                MarkPendingFailed(pending, currentStage, error, removed, remaining);
                return BuildFailureDto(pending, currentStage, error, removed, remaining, "cleanup_failed");
            }
        }

        private void UpdatePending(string operationId, Action<PendingCompleteUninstall> mutate)
        {
            var settings = _services.Settings.Load();
            var pending = settings.PendingUninstalls?.FirstOrDefault(
                p => string.Equals(p.OperationId, operationId, StringComparison.Ordinal));
            if (pending == null)
                return;
            mutate(pending);
            pending.UpdatedAtUtc = DateTime.UtcNow;
            _services.Settings.Save(settings, writeGameplayConfig: false);
        }

        private void MarkPendingFailed(
            PendingCompleteUninstall pending,
            string stage,
            string error,
            IReadOnlyList<string> removed,
            IReadOnlyList<string> remaining)
        {
            UpdatePending(pending.OperationId, p =>
            {
                p.State = "cleanup_failed";
                p.FailedStage = stage;
                p.LastError = error ?? string.Empty;
                p.RemovedItems = removed.ToList();
                p.RemainingItems = remaining.ToList();
                p.CanRetry = true;
            });
        }

        private static PendingCompleteUninstall SnapshotPending(PendingCompleteUninstall pending) => new()
        {
            OperationId = pending.OperationId,
            InstallationId = pending.InstallationId,
            GameFolderPath = pending.GameFolderPath,
            DisplayName = pending.DisplayName,
            State = pending.State,
            FailedStage = pending.FailedStage,
            LastError = pending.LastError,
            RemovedItems = pending.RemovedItems?.ToList() ?? new List<string>(),
            RemainingItems = pending.RemainingItems?.ToList() ?? new List<string>(),
            StartedAtUtc = pending.StartedAtUtc,
            UpdatedAtUtc = pending.UpdatedAtUtc,
            CanRetry = pending.CanRetry
        };

        private static InstallationResultDto BuildFailureDto(
            PendingCompleteUninstall pending,
            string stage,
            string? error,
            IReadOnlyList<string> removed,
            IReadOnlyList<string> remaining,
            string errorCode)
        {
            var lines = new List<string>
            {
                $"Target installation: {pending.DisplayName} ({pending.InstallationId})",
                $"Target folder: {pending.GameFolderPath}",
                $"Failed step: {stage}",
                "Already removed: " + (removed.Count == 0 ? "nothing yet" : string.Join("; ", removed)),
                "Still pending: " + (remaining.Count == 0 ? "verification" : string.Join("; ", remaining)),
                $"Retry is safe and keeps the original target (operation {pending.OperationId})."
            };
            if (!string.IsNullOrWhiteSpace(error))
                lines.Add("Error: " + error);

            return new InstallationResultDto
            {
                Success = false,
                Message = $"Complete uninstallation failed at '{stage}' for {pending.DisplayName}.",
                Details = string.Join(Environment.NewLine, lines),
                GameFolderPath = pending.GameFolderPath,
                ErrorMessage = error,
                ErrorCode = errorCode,
                OperationId = pending.OperationId,
                InstallationId = pending.InstallationId,
                FailedStage = stage,
                RemovedItems = removed.ToList(),
                RemainingItems = remaining.ToList(),
                CanRetry = true
            };
        }

        private static InstallationResultDto BuildSuccessDto(
            PendingCompleteUninstall pending,
            string message,
            string details,
            IReadOnlyList<string> removed) => new()
        {
            Success = true,
            Message = message,
            Details = details,
            GameFolderPath = pending.GameFolderPath,
            OperationId = pending.OperationId,
            InstallationId = pending.InstallationId,
            RemovedItems = removed.ToList(),
            RemainingItems = Array.Empty<string>(),
            CanRetry = false
        };

        private static string CombineDetails(string? first, string? second)
        {
            if (string.IsNullOrWhiteSpace(first))
                return second ?? string.Empty;
            if (string.IsNullOrWhiteSpace(second))
                return first;
            return first + Environment.NewLine + second;
        }

        public OperationResult LaunchGame()
        {
            if (!_services.OperationGate.TryEnter())
                return OperationResult.Failed("Another installation operation is already running.", "operation_in_progress");

            try
            {
                return _services.Launch.LaunchGame();
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        public OperationResult LaunchStaging(string stagingId)
        {
            if (!_services.OperationGate.TryEnter())
                return OperationResult.Failed("Another installation operation is already running.", "operation_in_progress");

            try
            {
                return _services.Launch.LaunchStaging(stagingId);
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        private static InstallationResultDto WithError(InstallationResultDto dto, string errorCode) =>
            new()
            {
                Success = false,
                Message = dto.Message,
                Details = dto.Details,
                GameFolderPath = dto.GameFolderPath,
                ErrorMessage = dto.ErrorMessage,
                ErrorCode = errorCode,
                ErrorParams = dto.ErrorParams,
                OperationId = dto.OperationId,
                InstallationId = dto.InstallationId,
                FailedStage = dto.FailedStage,
                RemovedItems = dto.RemovedItems,
                RemainingItems = dto.RemainingItems,
                CanRetry = dto.CanRetry
            };

        public OperationResult MarkInstalled(string gameFolderPath, string gameVersion)
        {
            if (!_services.OperationGate.TryEnter())
                return OperationResult.Failed("Another installation operation is already running.", "operation_in_progress");
            try
            {
                return _services.Installations.MarkInstalled(gameFolderPath, gameVersion);
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        public OperationResult MarkUninstalled(string? gameFolderPath = null)
        {
            if (!_services.OperationGate.TryEnter())
                return OperationResult.Failed("Another installation operation is already running.", "operation_in_progress");
            try
            {
                var path = gameFolderPath ?? GetActiveInstallationPath() ?? string.Empty;
                return _services.Installations.MarkUninstalled(path);
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        private static IProgress<InstallationProgress> CreateProgress(IProgress<InstallationProgressDto>? progress)
        {
            if (progress == null)
                return NoProgress;

            return new Progress<InstallationProgress>(value =>
                progress.Report(ApplicationContractMapper.ToDto(value)));
        }

        private static ContentReplacementDto ToDto(ContentPatcher.ContentReplacement replacement) => new()
        {
            Target = replacement.Target,
            FromFile = replacement.FromFile,
            IsEnabled = replacement.IsEnabled
        };
    }
}






