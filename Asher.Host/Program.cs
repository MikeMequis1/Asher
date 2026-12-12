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
        /// Applies an explicit, isolated data directory. Test tooling passes this so the host can
        /// never read or write the real user settings. An unusable directory is a hard failure:
        /// silently falling back to real settings would defeat the isolation.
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

                Directory.CreateDirectory(fullPath);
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
