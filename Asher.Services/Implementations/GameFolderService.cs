using Asher.Core;
using Asher.Core.Installations;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Services.Interfaces;

namespace Asher.Services.Implementations
{
    public class GameFolderService : IGameFolderService
    {
        private readonly IGameFolderDiscovery _discovery;

        public GameFolderService(IGameFolderDiscovery discovery)
        {
            _discovery = discovery;
        }

        public GameFolderInfo DetectGameFolder()
        {
            var settings = AsherSettings.Load();
            var active = InstallationCatalog.FindActive(settings);
            var configuredPath = active?.Path
                                ?? (settings.Installations.Count == 0 ? settings.GameFolderPath : null);
            var fromConfigured = TryGetValidPath(configuredPath, "Settings");
            if (fromConfigured != null)
                return fromConfigured;

            // A stale legacy GameFolderPath never wins over validated catalog entries. Prefer a
            // registered folder that is actually usable (executable present), never one that only
            // happens to exist on disk.
            foreach (var installation in settings.Installations)
            {
                var fromCatalog = TryGetValidPath(installation.Path, "Catalog");
                if (fromCatalog != null)
                    return fromCatalog;
            }

            var comparer = InstallationCatalog.GetComparer(PlatformInfo.Current.Kind);
            var seen = new HashSet<string>(comparer);

            foreach (var candidate in _discovery.EnumerateGameFolderCandidates())
            {
                if (string.IsNullOrWhiteSpace(candidate.Path) || !Directory.Exists(candidate.Path))
                    continue;

                var normalized = InstallationCatalog.NormalizePath(candidate.Path);
                if (!seen.Add(normalized))
                    continue;

                var info = GetInfo(normalized, candidate.Source);
                if (info.IsValid)
                    return info;
            }

            return CreateEmptyInfo();
        }

        public IReadOnlyList<GameFolderInfo> DetectGameFolders()
        {
            var comparer = InstallationCatalog.GetComparer(PlatformInfo.Current.Kind);
            var seen = new HashSet<string>(comparer);
            var folders = new List<GameFolderInfo>();

            foreach (var candidate in _discovery.EnumerateGameFolderCandidates())
            {
                if (string.IsNullOrWhiteSpace(candidate.Path) || !Directory.Exists(candidate.Path))
                    continue;

                var normalized = InstallationCatalog.NormalizePath(candidate.Path);
                if (!seen.Add(normalized))
                    continue;

                folders.Add(GetInfo(normalized, candidate.Source));
            }

            return folders;
        }

        private GameFolderInfo? TryGetValidPath(string? path, string source)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                return null;
            var info = GetInfo(path, source);
            return info.IsValid ? info : null;
        }

        public GameFolderInfo GetInfo(string folderPath)
        {
            return GetInfo(folderPath, "Manual");
        }

        private GameFolderInfo GetInfo(string folderPath, string source)
        {
            string exePath = Path.Combine(folderPath, AsherPaths.GameExecutableName);
            bool isValid = AsherPaths.IsValidGameFolder(folderPath);
            string version = string.Empty;

            if (File.Exists(exePath))
            {
                try
                {
                    version = System.Diagnostics.FileVersionInfo.GetVersionInfo(exePath).FileVersion ?? string.Empty;
                }
                catch { }
            }

            return new GameFolderInfo
            {
                Path = folderPath,
                Version = version,
                IsValid = isValid,
                Source = source
            };
        }

        private GameFolderInfo CreateEmptyInfo()
        {
            return new GameFolderInfo
            {
                Path = string.Empty,
                Version = string.Empty,
                IsValid = false,
                Source = string.Empty
            };
        }
    }
}
