using System.Diagnostics;
using System.Text.Json;

namespace Asher.Host.TestClient
{
    internal static class Program
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private static int Main()
        {
            var hostPath = ResolveHostPath();
            Console.Error.WriteLine($"[test-client] launching: {hostPath}");

            // Isolation: the host reads/writes settings only inside this throwaway directory.
            var dataDirectory = Path.Combine(
                Path.GetTempPath(),
                "asher-testclient-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dataDirectory);
            var realSettings = RealSettingsPaths(hostPath);
            var realBefore = realSettings.ToDictionary(path => path, Snapshot);

            try
            {
                return RunSession(hostPath, dataDirectory, realBefore);
            }
            finally
            {
                try
                {
                    if (Directory.Exists(dataDirectory))
                        Directory.Delete(dataDirectory, recursive: true);
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"[WARN] could not delete {dataDirectory}: {ex.Message}");
                }
            }
        }

        private static int RunSession(
            string hostPath,
            string dataDirectory,
            IReadOnlyDictionary<string, string> realBefore)
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = hostPath,
                    Arguments = $"--jsonl --data-dir \"{dataDirectory}\"",
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = System.Text.Encoding.UTF8,
                    StandardErrorEncoding = System.Text.Encoding.UTF8
                }
            };

            process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                    Console.Error.WriteLine(e.Data);
            };

            if (!process.Start())
            {
                Console.Error.WriteLine("[test-client] failed to start host process.");
                return 1;
            }

            process.BeginErrorReadLine();

            var reader = process.StandardOutput;
            var writer = process.StandardInput;

            var failures = 0;
            failures += WaitForReady(reader);
            failures += TestGetSettings(writer, reader);
            failures += TestMarkInstalledUninstalled(writer, reader);
            failures += TestDetectGameFolder(writer, reader);
            failures += TestGetInstallState(writer, reader);
            failures += TestGetMods(writer, reader);
            failures += TestGetAudioManagerState(writer, reader);
            failures += TestInvalidRequest(writer, reader);
            failures += TestInstallProgress(writer, reader);
            failures += TestCancellation(writer, reader);
            failures += TestOptInModules(writer, reader);
            failures += TestIsolatedSettings(dataDirectory, realBefore);
            failures += TestShutdown(writer, reader);

            if (!process.WaitForExit(10000))
            {
                Console.Error.WriteLine("[test-client] host did not exit after shutdown.");
                failures++;
            }

            Console.Error.WriteLine(failures == 0
                ? "[test-client] all protocol checks passed"
                : $"[test-client] completed with {failures} failure(s)");

            return failures == 0 ? 0 : 1;
        }

        /// <summary>
        /// Settings files the host would use in production: the portable copy next to the host
        /// executable and the per-user profile under %APPDATA%.
        /// </summary>
        private static string[] RealSettingsPaths(string hostPath)
        {
            var portable = Path.Combine(
                Path.GetDirectoryName(hostPath) ?? string.Empty,
                "settings.json");
            var roaming = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Asher",
                "settings.json");
            return new[] { portable, roaming };
        }

        private static string Snapshot(string path)
        {
            try
            {
                return File.Exists(path)
                    ? Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))
                    : "<missing>";
            }
            catch (Exception ex)
            {
                return "<error:" + ex.GetType().Name + ">";
            }
        }

        private static int TestIsolatedSettings(
            string dataDirectory,
            IReadOnlyDictionary<string, string> realBefore)
        {
            var failures = 0;
            var isolated = Path.Combine(dataDirectory, "settings.json");
            if (!File.Exists(isolated))
            {
                Console.Error.WriteLine("[FAIL] isolated settings were not written to --data-dir");
                failures++;
            }
            else if (!File.ReadAllText(isolated).Contains("asher-jsonl-mark-"))
            {
                Console.Error.WriteLine("[FAIL] isolated settings did not record the probe installation");
                failures++;
            }
            else
            {
                Console.Error.WriteLine("[OK] isolated settings persisted inside --data-dir");
            }

            foreach (var (path, before) in realBefore)
            {
                var after = Snapshot(path);
                if (after != before)
                {
                    Console.Error.WriteLine($"[FAIL] real settings changed: {path}");
                    failures++;
                }
            }

            if (failures == 0)
                Console.Error.WriteLine("[OK] real settings untouched (byte-identical)");

            return failures;
        }

        private static int WaitForReady(StreamReader reader)
        {
            var line = reader.ReadLine();
            if (line == null)
            {
                Console.Error.WriteLine("[FAIL] ready: no output from host");
                return 1;
            }

            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.GetProperty("type").GetString() == "event"
                && root.GetProperty("event").GetString() == "ready")
            {
                Console.Error.WriteLine("[OK] ready event");
                return 0;
            }

            Console.Error.WriteLine($"[FAIL] ready: unexpected message: {line}");
            return 1;
        }

        private static int TestGetSettings(StreamWriter writer, StreamReader reader)
        {
            WriteRequest(writer, "1", "getSettings");
            var response = ReadResponse(reader, "1");
            return response.Success ? 0 : 1;
        }

        private static int TestMarkInstalledUninstalled(StreamWriter writer, StreamReader reader)
        {
            var probePath = Path.Combine(Path.GetTempPath(), "asher-jsonl-mark-" + Guid.NewGuid().ToString("N"));

            WriteRequest(writer, "mark-in", "markInstalled", new { gameFolderPath = probePath, gameVersion = "test" });
            if (!ReadResponse(reader, "mark-in").Success)
            {
                Console.Error.WriteLine("[FAIL] markInstalled");
                return 1;
            }

            WriteRequest(writer, "mark-settings", "getSettings");
            var settingsResponse = ReadResponse(reader, "mark-settings");
            if (!settingsResponse.Success)
            {
                Console.Error.WriteLine("[FAIL] getSettings after markInstalled");
                return 1;
            }

            WriteRequest(writer, "mark-out", "markUninstalled");
            if (!ReadResponse(reader, "mark-out").Success)
            {
                Console.Error.WriteLine("[FAIL] markUninstalled");
                return 1;
            }

            Console.Error.WriteLine("[OK] markInstalled / markUninstalled");
            return 0;
        }

        private static int TestDetectGameFolder(StreamWriter writer, StreamReader reader)
        {
            WriteRequest(writer, "2", "detectGameFolder");
            var response = ReadResponse(reader, "2");
            return response.Success ? 0 : 1;
        }

        private static int TestGetInstallState(StreamWriter writer, StreamReader reader)
        {
            var probePath = Path.Combine(Path.GetTempPath(), "asher-jsonl-state-" + Guid.NewGuid().ToString("N"));

            WriteRequest(writer, "install-state", "getInstallState", new { gameFolderPath = probePath });
            if (!ReadResponse(reader, "install-state").Success)
            {
                Console.Error.WriteLine("[FAIL] getInstallState");
                return 1;
            }

            Console.Error.WriteLine("[OK] getInstallState");
            return 0;
        }

        private static int TestGetMods(StreamWriter writer, StreamReader reader)
        {
            WriteRequest(writer, "3", "getMods");
            var response = ReadResponse(reader, "3");
            return response.Success ? 0 : 1;
        }

        private static int TestGetAudioManagerState(StreamWriter writer, StreamReader reader)
        {
            WriteRequest(writer, "audio-state", "getAudioManagerState");
            var response = ReadResponse(reader, "audio-state");
            if (response.Success)
            {
                Console.Error.WriteLine("[OK] getAudioManagerState");
                return 0;
            }
            Console.Error.WriteLine("[FAIL] getAudioManagerState");
            return 1;
        }

        private static int TestInvalidRequest(StreamWriter writer, StreamReader reader)
        {
            writer.WriteLine("not-json");
            writer.Flush();
            var response = ReadNextResponse(reader);
            if (!response.Success && response.ErrorCode == "invalid_request")
            {
                Console.Error.WriteLine("[OK] invalid request error");
                return 0;
            }

            Console.Error.WriteLine("[FAIL] invalid request: expected structured error");
            return 1;
        }

        private static int TestInstallProgress(StreamWriter writer, StreamReader reader)
        {
            var tempPath = Path.Combine(Path.GetTempPath(), "asher-jsonl-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempPath);

            try
            {
                var payload = JsonSerializer.Serialize(new
                {
                    requestId = "4",
                    method = "install",
                    @params = new
                    {
                        path = tempPath,
                        version = "test",
                        isValid = false,
                        source = "test-client"
                    }
                }, JsonOptions);

                writer.WriteLine(payload);
                writer.Flush();

                var sawProgress = false;
                var sawResponse = false;

                while (!sawResponse)
                {
                    var line = reader.ReadLine();
                    if (line == null)
                    {
                        Console.Error.WriteLine("[FAIL] install progress: host closed stdout");
                        return 1;
                    }

                    using var doc = JsonDocument.Parse(line);
                    var root = doc.RootElement;
                    var type = root.GetProperty("type").GetString();

                    if (type == "progress" && root.GetProperty("requestId").GetString() == "4")
                    {
                        sawProgress = true;
                        continue;
                    }

                    if (type == "response" && root.GetProperty("requestId").GetString() == "4")
                    {
                        sawResponse = true;
                    }
                }

                if (!sawProgress)
                {
                    Console.Error.WriteLine("[WARN] install progress: no progress events (operation may have failed before reporting)");
                }
                else
                {
                    Console.Error.WriteLine("[OK] install progress events");
                }

                Console.Error.WriteLine("[OK] install final response");
                return 0;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(tempPath))
                        Directory.Delete(tempPath, recursive: true);
                }
                catch
                {
                    // Best-effort cleanup of temp test folder.
                }
            }
        }

        private static int TestCancellation(StreamWriter writer, StreamReader reader)
        {
            WriteRequest(writer, "cancel-missing", "cancel", new { targetRequestId = "does-not-exist" });
            var missing = ReadResponse(reader, "cancel-missing");
            if (missing.Success || missing.ErrorCode != "not_found")
            {
                Console.Error.WriteLine("[FAIL] cancel missing target should return not_found");
                return 1;
            }

            Console.Error.WriteLine("[OK] cancel missing target");
            return 0;
        }

        private static int TestOptInModules(StreamWriter writer, StreamReader reader)
        {
            var game = Path.Combine(Path.GetTempPath(), "asher-optin-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(game);
            File.WriteAllText(Path.Combine(game, "DustAET.exe"), "stub");

            try
            {
                WriteRequest(writer, "optin-install", "install", new
                {
                    path = game,
                    version = "test",
                    isValid = true,
                    source = "test-client"
                });
                var installed = ReadResultElement(reader, "optin-install");
                if (installed is not { } installResult
                    || !installResult.TryGetProperty("success", out var installOk)
                    || !installOk.GetBoolean())
                {
                    Console.Error.WriteLine("[FAIL] opt-in: Asher install did not succeed");
                    return 1;
                }
                Console.Error.WriteLine("[OK] opt-in: Asher installed into a disposable folder");

                // The UI marks the installation after a successful install; module resolution
                // depends on an active installation with Asher installed.
                WriteRequest(writer, "optin-mark", "markInstalled", new
                {
                    gameFolderPath = game,
                    gameVersion = "test"
                });
                if (!ReadResponse(reader, "optin-mark").Success)
                {
                    Console.Error.WriteLine("[FAIL] opt-in: markInstalled failed");
                    return 1;
                }

                WriteRequest(writer, "optin-list", "listOptInModules");
                var list = ReadResultElement(reader, "optin-list");
                if (list is not { ValueKind: JsonValueKind.Array } modules)
                {
                    Console.Error.WriteLine("[FAIL] opt-in: listOptInModules returned no array");
                    return 1;
                }

                var contentPatcher = FindModule(modules, "content-patcher");
                if (contentPatcher is null)
                {
                    Console.Error.WriteLine("[FAIL] opt-in: content-patcher missing from the catalog");
                    return 1;
                }
                if (contentPatcher.Value.GetProperty("availability").GetString() != "available")
                {
                    Console.Error.WriteLine("[WARN] opt-in: payload has no usable content-patcher; skipped");
                    return 0;
                }

                var installCode = InstallModule(writer, reader, "optin-cp", "content-patcher");
                if (installCode != "installed")
                {
                    Console.Error.WriteLine($"[FAIL] opt-in: content-patcher install code {installCode ?? "<null>"}");
                    return 1;
                }

                if (!TryGetModState(writer, reader, "Asher.Patching.ContentPatcher.dll", out var enabledAfterInstall)
                    || enabledAfterInstall)
                {
                    Console.Error.WriteLine("[FAIL] opt-in: content-patcher should be installed and disabled");
                    return 1;
                }

                WriteRequest(writer, "optin-enable", "setModEnabled", new
                {
                    fileName = "Asher.Patching.ContentPatcher.dll",
                    enabled = true
                });
                if (!ReadResponse(reader, "optin-enable").Success
                    || !TryGetModState(writer, reader, "Asher.Patching.ContentPatcher.dll", out var enabled)
                    || !enabled)
                {
                    Console.Error.WriteLine("[FAIL] opt-in: enabling content-patcher failed");
                    return 1;
                }

                WriteRequest(writer, "optin-disable", "setModEnabled", new
                {
                    fileName = "Asher.Patching.ContentPatcher.dll",
                    enabled = false
                });
                if (!ReadResponse(reader, "optin-disable").Success
                    || !TryGetModState(writer, reader, "Asher.Patching.ContentPatcher.dll", out var disabled)
                    || disabled)
                {
                    Console.Error.WriteLine("[FAIL] opt-in: disabling content-patcher failed");
                    return 1;
                }

                var secondCode = InstallModule(writer, reader, "optin-cp-again", "content-patcher");
                if (secondCode != "already_installed")
                {
                    Console.Error.WriteLine($"[FAIL] opt-in: repeated install code {secondCode ?? "<null>"}");
                    return 1;
                }
                Console.Error.WriteLine("[OK] opt-in: content-patcher install/enable/disable/idempotence");

                var richPresence = FindModule(modules, "rich-presence");
                if (richPresence is not null
                    && richPresence.Value.GetProperty("availability").GetString() == "available")
                {
                    var presenceCode = InstallModule(writer, reader, "optin-rp", "rich-presence");
                    if (presenceCode is not ("installed" or "already_installed"))
                    {
                        Console.Error.WriteLine($"[FAIL] opt-in: rich-presence install code {presenceCode ?? "<null>"}");
                        return 1;
                    }
                    Console.Error.WriteLine("[OK] opt-in: rich-presence installed");
                }
                else
                {
                    Console.Error.WriteLine("[WARN] opt-in: rich-presence not available in this payload");
                }

                WriteRequest(writer, "optin-uninstall", "uninstall", new { gameFolderPath = game });
                var uninstalled = ReadResultElement(reader, "optin-uninstall");
                if (uninstalled is not { } uninstallResult
                    || !uninstallResult.TryGetProperty("success", out var uninstallOk)
                    || !uninstallOk.GetBoolean())
                {
                    Console.Error.WriteLine("[FAIL] opt-in: uninstall did not succeed");
                    return 1;
                }

                if (Directory.GetFiles(
                        Path.Combine(game, "Asher"),
                        "Asher.Patching.*.dll",
                        SearchOption.AllDirectories).Length > 0)
                {
                    Console.Error.WriteLine("[FAIL] opt-in: module DLLs survived the uninstall");
                    return 1;
                }

                Console.Error.WriteLine("[OK] opt-in: uninstall removed the module files");
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[FAIL] opt-in: {ex.Message}");
                return 1;
            }
            finally
            {
                try
                {
                    if (Directory.Exists(game))
                        Directory.Delete(game, recursive: true);
                }
                catch
                {
                    // Best effort cleanup of the disposable game folder.
                }
            }
        }

        private static JsonElement? FindModule(JsonElement modules, string id)
        {
            foreach (var module in modules.EnumerateArray())
            {
                if (module.TryGetProperty("id", out var idElement)
                    && idElement.GetString() == id)
                {
                    return module;
                }
            }

            return null;
        }

        private static string? InstallModule(
            StreamWriter writer,
            StreamReader reader,
            string requestId,
            string moduleId)
        {
            WriteRequest(writer, requestId, "installModule", new { moduleId });
            var result = ReadResultElement(reader, requestId);
            if (result is not { } element)
                return null;

            var success = element.GetProperty("success").GetBoolean();
            var code = element.TryGetProperty("code", out var codeElement) ? codeElement.GetString() : null;
            if (!success)
            {
                var message = element.TryGetProperty("errorMessage", out var messageElement)
                    ? messageElement.GetString()
                    : null;
                Console.Error.WriteLine($"[INFO] installModule {moduleId}: code={code} message={message}");
            }

            return code;
        }

        private static bool TryGetModState(
            StreamWriter writer,
            StreamReader reader,
            string fileName,
            out bool enabled)
        {
            enabled = false;
            WriteRequest(writer, "optin-mods", "getMods");
            var mods = ReadResultElement(reader, "optin-mods");
            if (mods is not { ValueKind: JsonValueKind.Array } list)
                return false;

            foreach (var mod in list.EnumerateArray())
            {
                if (mod.TryGetProperty("fileName", out var name)
                    && name.GetString() == fileName)
                {
                    enabled = mod.GetProperty("isEnabled").GetBoolean();
                    return true;
                }
            }

            return false;
        }

        private static int TestShutdown(StreamWriter writer, StreamReader reader)
        {
            WriteRequest(writer, "5", "shutdown");
            var response = ReadResponse(reader, "5");
            if (!response.Success)
                return 1;

            writer.Close();
            Console.Error.WriteLine("[OK] shutdown request");
            return 0;
        }

        private static void WriteRequest(StreamWriter writer, string requestId, string method, object? parameters = null)
        {
            string line;
            if (parameters == null)
            {
                line = JsonSerializer.Serialize(new { requestId, method }, JsonOptions);
            }
            else
            {
                line = JsonSerializer.Serialize(new { requestId, method, @params = parameters }, JsonOptions);
            }

            writer.WriteLine(line);
            writer.Flush();
        }

        private static (bool Success, string? ErrorCode) ReadResponse(StreamReader reader, string requestId)
        {
            while (true)
            {
                var response = ReadNextResponse(reader);
                if (response.RequestId == requestId)
                    return (response.Success, response.ErrorCode);
            }
        }

        private static (bool Success, string? RequestId, string? ErrorCode) ReadNextResponse(StreamReader reader)
        {
            var line = reader.ReadLine();
            if (line == null)
                throw new InvalidOperationException("Host stdout closed unexpectedly.");

            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            var type = root.GetProperty("type").GetString();

            if (type == "progress")
                return (false, root.GetProperty("requestId").GetString(), null);

            if (type != "response")
                throw new InvalidOperationException($"Unexpected message type: {type}");

            var requestId = root.TryGetProperty("requestId", out var requestIdElement)
                ? requestIdElement.GetString()
                : null;
            var success = root.GetProperty("success").GetBoolean();
            string? errorCode = null;
            if (root.TryGetProperty("error", out var errorElement)
                && errorElement.TryGetProperty("code", out var codeElement))
            {
                errorCode = codeElement.GetString();
            }

            if (success)
                Console.Error.WriteLine($"[OK] response {requestId}");
            else
                Console.Error.WriteLine($"[INFO] response {requestId} failed: {errorCode}");

            return (success, requestId, errorCode);
        }

        /// <summary>Reads the raw result payload of one response, skipping progress events.</summary>
        private static JsonElement? ReadResultElement(StreamReader reader, string requestId)
        {
            while (true)
            {
                var line = reader.ReadLine();
                if (line == null)
                    throw new InvalidOperationException("Host stdout closed unexpectedly.");

                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                var type = root.GetProperty("type").GetString();
                if (type == "progress")
                    continue;
                if (type != "response")
                    throw new InvalidOperationException($"Unexpected message type: {type}");

                var id = root.TryGetProperty("requestId", out var requestIdElement)
                    ? requestIdElement.GetString()
                    : null;
                if (id != requestId)
                    continue;
                if (!root.GetProperty("success").GetBoolean())
                    return null;

                return root.TryGetProperty("result", out var result) && result.ValueKind != JsonValueKind.Null
                    ? result.Clone()
                    : null;
            }
        }

        private static string ResolveHostPath()
        {
            var baseDir = AppContext.BaseDirectory;
            var candidates = new[]
            {
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "..", "..", "Asher.Host", "bin", "x86", "Debug", "net8.0", "Asher.Host.exe")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "Asher.Host", "bin", "x86", "Debug", "net8.0", "Asher.Host.exe")),
                Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "Asher.Host", "bin", "x86", "Debug", "net8.0", "Asher.Host.exe")),
                Path.GetFullPath(Path.Combine(baseDir, "Asher.Host.exe"))
            };

            foreach (var candidate in candidates)
            {
                if (File.Exists(candidate))
                    return candidate;
            }

            throw new FileNotFoundException("Could not locate Asher.Host.exe for test client.");
        }
    }
}
