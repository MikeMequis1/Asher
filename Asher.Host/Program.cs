using Asher.Core;
using Asher.Host.Jsonl;

namespace Asher.Host
{
    internal static class Program
    {
        private const string DataDirectoryArgument = "--data-dir";

        private static int Main(string[] args)
        {
            if (!TryApplyDataDirectory(args, out var error))
            {
                Console.Error.WriteLine(error);
                return 2;
            }

            if (args.Contains("--jsonl", StringComparer.OrdinalIgnoreCase))
                return JsonlHostSession.RunFromHostAsync().GetAwaiter().GetResult();

            return SmokeRunner.Run(args);
        }

        /// <summary>
        /// Applies an explicit, isolated data directory. The directory must already exist and be
        /// writable: missing, file, invalid or inaccessible paths are a hard failure before any
        /// service is created. There is intentionally no fallback to the real user profile.
        /// </summary>
        private static bool TryApplyDataDirectory(string[] args, out string error)
        {
            error = string.Empty;
            var index = Array.FindIndex(args, value =>
                string.Equals(value, DataDirectoryArgument, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
                return true;

            if (index + 1 >= args.Length || string.IsNullOrWhiteSpace(args[index + 1]))
            {
                error = $"{DataDirectoryArgument} requires a directory path.";
                return false;
            }

            var directory = args[index + 1];
            try
            {
                var fullPath = Path.GetFullPath(directory);
                if (File.Exists(fullPath))
                {
                    error = $"{DataDirectoryArgument} points to a file, not a directory: {fullPath}";
                    return false;
                }
                if (!Directory.Exists(fullPath))
                {
                    error = $"{DataDirectoryArgument} directory does not exist: {fullPath}";
                    return false;
                }

                var probePath = Path.Combine(
                    fullPath,
                    ".asher-write-probe-" + Guid.NewGuid().ToString("N"));
                try
                {
                    File.WriteAllText(probePath, string.Empty);
                    File.Delete(probePath);
                }
                finally
                {
                    try
                    {
                        if (File.Exists(probePath))
                            File.Delete(probePath);
                    }
                    catch
                    {
                    }
                }

                AsherPaths.SetConfigDirectoryOverride(fullPath);
                return true;
            }
            catch (Exception ex)
            {
                error = $"Could not use {DataDirectoryArgument} '{directory}': {ex.Message}";
                return false;
            }
        }
    }
}
