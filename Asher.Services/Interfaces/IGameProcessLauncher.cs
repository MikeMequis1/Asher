namespace Asher.Services.Interfaces
{
    public sealed class ProcessLaunchError
    {
        public ProcessLaunchError(
            string code,
            string? message = null,
            IReadOnlyDictionary<string, string>? parameters = null)
        {
            Code = code;
            Message = message;
            Params = parameters;
        }

        public string Code { get; }
        public string? Message { get; }
        public IReadOnlyDictionary<string, string>? Params { get; }
    }

    /// <summary>
    /// Platform-specific process start for the game executable.
    /// Windows starts the swapped launcher directly; Linux must export the bootstrap
    /// environment (LD_PRELOAD, ASHER_*, MONO_PATH) before starting the native DustAET.
    /// </summary>
    public interface IGameProcessLauncher
    {
        bool TryStart(string executablePath, string workingDirectory, out string? errorMessage);

        bool TryStartDetailed(
            string executablePath,
            string workingDirectory,
            out ProcessLaunchError? error)
        {
            if (TryStart(executablePath, workingDirectory, out var errorMessage))
            {
                error = null;
                return true;
            }

            error = new ProcessLaunchError("launch_failed", errorMessage);
            return false;
        }

        bool TryStartDetailed(
            string executablePath,
            string workingDirectory,
            IReadOnlyDictionary<string, string>? environment,
            out ProcessLaunchError? error) =>
            TryStartDetailed(executablePath, workingDirectory, out error);
    }
}
