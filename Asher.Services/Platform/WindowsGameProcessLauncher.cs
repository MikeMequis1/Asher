using System.Diagnostics;
using System.Text;
using Asher.Services.Interfaces;

namespace Asher.Services.Platform
{
    /// <summary>
    /// Windows launches the swapped launcher (DustAET.exe) and waits for the launcher status file
    /// to confirm that runtime initialization reached game startup or failed with a fatal stage.
    /// </summary>
    public sealed class WindowsGameProcessLauncher : IGameProcessLauncher
    {
        private const string LaunchIdVariable = "ASHER_LAUNCH_ID";
        private const int StartupWaitMilliseconds = 15000;
        // Launchers installed before the launch-status protocol never write a status file.
        // If no status for this launch appears quickly, fall back to legacy fire-and-forget.
        private const int LegacyStatusGraceMilliseconds = 2000;
        private readonly IProcessStarter _starter;
        private readonly int _startupWaitMilliseconds;

        public WindowsGameProcessLauncher(IProcessStarter starter)
            : this(starter, StartupWaitMilliseconds)
        {
        }

        public WindowsGameProcessLauncher(IProcessStarter starter, int startupWaitMilliseconds)
        {
            _starter = starter;
            _startupWaitMilliseconds = Math.Max(0, startupWaitMilliseconds);
        }

        public bool TryStart(string executablePath, string workingDirectory, out string? errorMessage)
        {
            var started = TryStartDetailed(executablePath, workingDirectory, out var error);
            errorMessage = error?.Message;
            return started;
        }

        public bool TryStartDetailed(
            string executablePath,
            string workingDirectory,
            out ProcessLaunchError? error) =>
            TryStartDetailed(executablePath, workingDirectory, null, out error);

        public bool TryStartDetailed(
            string executablePath,
            string workingDirectory,
            IReadOnlyDictionary<string, string>? environment,
            out ProcessLaunchError? error)
        {
            var launchId = Guid.NewGuid().ToString("N");
            var statusPath = Path.Combine(workingDirectory, "Asher", "AsherLogs", "launch-status.txt");
            try
            {
                var startInfo = new ProcessStartInfo
                {
                    FileName = executablePath,
                    WorkingDirectory = workingDirectory,
                    UseShellExecute = false
                };
                startInfo.Environment[LaunchIdVariable] = launchId;
                if (environment != null)
                {
                    foreach (var pair in environment)
                    {
                        if (!string.IsNullOrWhiteSpace(pair.Key))
                            startInfo.Environment[pair.Key] = pair.Value ?? string.Empty;
                    }
                }
                _starter.Start(startInfo);

                // Tests and explicit failure paths may start a non-existent executable through a
                // fake starter; only wait for a real launcher executable to write its status.
                if (!File.Exists(executablePath) || _startupWaitMilliseconds == 0)
                {
                    error = null;
                    return true;
                }

                var startedAt = Environment.TickCount64;
                var deadline = startedAt + _startupWaitMilliseconds;
                var legacyDeadline = startedAt + Math.Min(LegacyStatusGraceMilliseconds, _startupWaitMilliseconds);
                var protocolObserved = false;
                while (true)
                {
                    var status = TryReadStatus(statusPath);
                    if (status != null && string.Equals(status.LaunchId, launchId, StringComparison.Ordinal))
                    {
                        protocolObserved = true;
                        if (string.Equals(status.Stage, "fatal", StringComparison.OrdinalIgnoreCase))
                        {
                            var stage = string.IsNullOrWhiteSpace(status.FailureStage) ? "bootstrap" : status.FailureStage;
                            var code = string.IsNullOrWhiteSpace(status.ErrorCode)
                                ? "launcher_fatal"
                                : status.ErrorCode;
                            error = new ProcessLaunchError(
                                code,
                                $"Falha fatal do Launcher no estágio '{stage}': {status.Message}",
                                new Dictionary<string, string>
                                {
                                    ["stage"] = stage,
                                    ["detail"] = status.Message
                                });
                            return false;
                        }
                        if (string.Equals(status.Stage, "game-starting", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(status.Stage, "game-exited", StringComparison.OrdinalIgnoreCase))
                        {
                            error = null;
                            return true;
                        }
                    }

                    var now = Environment.TickCount64;
                    if (!protocolObserved && now >= legacyDeadline)
                    {
                        // Legacy launcher: no status protocol to supervise, keep the old success path.
                        error = null;
                        return true;
                    }
                    if (now >= deadline)
                        break;

                    Thread.Sleep(100);
                }

                error = new ProcessLaunchError(
                    "launcher_timeout",
                    "O Launcher não confirmou a inicialização do jogo dentro do tempo limite.");
                return false;
            }
            catch (Exception ex)
            {
                error = new ProcessLaunchError(
                    "launch_failed",
                    $"Falha ao iniciar o jogo: {ex.Message}",
                    new Dictionary<string, string> { ["detail"] = ex.Message });
                return false;
            }
        }

        private sealed class LaunchStatus
        {
            public string LaunchId { get; init; } = string.Empty;
            public string Stage { get; init; } = string.Empty;
            public string FailureStage { get; init; } = string.Empty;
            public string ErrorCode { get; init; } = string.Empty;
            public string Message { get; init; } = string.Empty;
        }

        private static LaunchStatus? TryReadStatus(string statusPath)
        {
            try
            {
                if (!File.Exists(statusPath))
                    return null;
                var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                // Share read/write/delete so the launcher can atomically replace the status file
                // while the manager is polling it.
                var lines = new List<string>();
                using (var stream = new FileStream(
                    statusPath,
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.ReadWrite | FileShare.Delete))
                using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
                {
                    string? line;
                    while ((line = reader.ReadLine()) != null)
                        lines.Add(line);
                }
                foreach (var line in lines)
                {
                    var index = line.IndexOf('=');
                    if (index <= 0) continue;
                    values[line[..index]] = line[(index + 1)..];
                }
                values.TryGetValue("launchId", out var launchId);
                values.TryGetValue("stage", out var stage);
                values.TryGetValue("failureStage", out var failureStage);
                values.TryGetValue("errorCode", out var errorCode);
                values.TryGetValue("messageB64", out var encoded);
                var message = string.Empty;
                if (!string.IsNullOrWhiteSpace(encoded))
                {
                    try { message = Encoding.UTF8.GetString(Convert.FromBase64String(encoded)); }
                    catch { message = encoded; }
                }
                return new LaunchStatus
                {
                    LaunchId = launchId ?? string.Empty,
                    Stage = stage ?? string.Empty,
                    FailureStage = failureStage ?? string.Empty,
                    ErrorCode = errorCode ?? string.Empty,
                    Message = message
                };
            }
            catch
            {
                return null;
            }
        }
    }
}
