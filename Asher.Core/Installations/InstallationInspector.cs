using Asher.Core.Models;
using Asher.Core.Platform;
using System.Diagnostics;

namespace Asher.Core.Installations
{
    /// <summary>
    /// Reads on-disk facts about a game folder. Read-only: it never writes to the game.
    /// </summary>
    public static class InstallationInspector
    {
        private static readonly string[] SteamMarkers =
        {
            "steam_api.dll",
            "SteamWrapped.dll"
        };

        public static GameInstallationAvailability GetAvailability(string folderPath, IPlatformInfo platform)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
                return GameInstallationAvailability.Unavailable;

            if (File.Exists(Path.Combine(folderPath, platform.GameExecutableName)))
                return GameInstallationAvailability.Valid;

            if (HasAsherMarker(folderPath, platform))
                return GameInstallationAvailability.Incomplete;

            return GameInstallationAvailability.Invalid;
        }

        public static string DetectDistribution(string folderPath, string sourceHint)
        {
            if (!string.IsNullOrWhiteSpace(folderPath) && Directory.Exists(folderPath))
            {
                if (SteamMarkers.Any(marker => File.Exists(Path.Combine(folderPath, marker))))
                    return "Steam";

                try
                {
                    if (Directory.EnumerateFiles(folderPath, "goggame-*.info").Any())
                        return "GOG";
                }
                catch
                {
                    // Unreadable folder: fall back to the discovery source.
                }

                if (folderPath.Contains("humble", StringComparison.OrdinalIgnoreCase))
                    return "Humble";
            }

            return sourceHint is "Steam" or "GOG" or "Humble" ? sourceHint : "Unknown";
        }

        public static string DetectVersion(string folderPath, IPlatformInfo platform)
        {
            if (string.IsNullOrWhiteSpace(folderPath))
                return string.Empty;

            try
            {
                var executable = Path.Combine(folderPath, platform.GameExecutableName);
                return File.Exists(executable)
                    ? FileVersionInfo.GetVersionInfo(executable).FileVersion ?? string.Empty
                    : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// Coarse install state used when a full runtime check is unavailable: installed,
        /// partial (marker/runtime residue) or notInstalled.
        /// </summary>
        public static string GetAsherState(string folderPath, IPlatformInfo platform)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
                return "notInstalled";

            if (AsherPaths.IsAsherInstalledIn(folderPath, platform))
                return "installed";

            if (HasAsherMarker(folderPath, platform)
                || File.Exists(Path.Combine(AsherPaths.GetRuntimeFolderPath(folderPath), "Asher.Runtime.dll")))
            {
                return "partial";
            }

            return "notInstalled";
        }

        public static string DetectAsherVersion(string folderPath)
        {
            if (string.IsNullOrWhiteSpace(folderPath))
                return string.Empty;

            try
            {
                var runtime = Path.Combine(
                    AsherPaths.GetRuntimeFolderPath(folderPath),
                    "Asher.Runtime.dll");

                return File.Exists(runtime)
                    ? FileVersionInfo.GetVersionInfo(runtime).FileVersion ?? string.Empty
                    : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        public static GameInstallation Create(
            string folderPath,
            string sourceHint,
            IPlatformInfo platform,
            DateTime? addedAtUtc = null)
        {
            var normalized = InstallationCatalog.NormalizePath(folderPath);

            return new GameInstallation
            {
                Id = Guid.NewGuid().ToString("N"),
                DisplayName = GetDisplayName(normalized),
                Path = normalized,
                Distribution = DetectDistribution(normalized, sourceHint),
                Version = DetectVersion(normalized, platform),
                AsherState = GetAsherState(normalized, platform),
                AsherVersion = DetectAsherVersion(normalized),
                AddedAtUtc = addedAtUtc ?? DateTime.UtcNow
            };
        }

        internal static string GetDisplayName(string folderPath)
        {
            var trimmed = folderPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var name = Path.GetFileName(trimmed);
            return string.IsNullOrWhiteSpace(name) ? folderPath : name;
        }

        private static bool HasAsherMarker(string folderPath, IPlatformInfo platform)
        {
            if (!string.IsNullOrEmpty(platform.RealGameExecutableName)
                && File.Exists(Path.Combine(folderPath, platform.RealGameExecutableName)))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(platform.BootstrapLibraryName)
                && File.Exists(AsherPaths.GetBootstrapLibraryPath(folderPath, platform)))
            {
                return true;
            }

            return File.Exists(Path.Combine(AsherPaths.GetRuntimeFolderPath(folderPath), "Asher.Runtime.dll"));
        }
    }
}
