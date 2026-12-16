using Asher.Core;
using Asher.Services.Interfaces;

namespace Asher.Services.Platform
{
    /// <summary>
    /// Windows discovery: common Steam/GOG/Humble roots (user folders plus every fixed drive),
    /// libraryfolders.vdf parsing, an Asher-installed scan, then a bounded brute-force search.
    /// Every source enumerates all matches so the manager can register more than one installation.
    /// </summary>
    public sealed class WindowsGameFolderDiscovery : IGameFolderDiscovery
    {
        private static readonly string[] DustFolderNames =
        {
            "DustAET", "Dust An Elysian Tail", "Dust: An Elysian Tail", "Dust - An Elysian Tail"
        };

        public IEnumerable<GameFolderCandidate> EnumerateGameFolderCandidates()
        {
            foreach (var path in GetSteamPaths())
                yield return new GameFolderCandidate(path, "Steam");

            foreach (var path in GetGogPaths())
                yield return new GameFolderCandidate(path, "GOG");

            foreach (var path in GetHumblePaths())
                yield return new GameFolderCandidate(path, "Humble");

            foreach (var path in FindAsherInstalledFolders())
                yield return new GameFolderCandidate(path, "Installed");

            foreach (var path in SearchForDustFolders())
                yield return new GameFolderCandidate(path, "Search");
        }

        private static IEnumerable<string> GetSteamPaths()
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var steamPath in GetSteamLocations().Where(Directory.Exists))
            {
                foreach (var name in DustFolderNames)
                {
                    var candidate = Path.Combine(steamPath, "steamapps", "common", name);
                    if (Directory.Exists(candidate) && seen.Add(candidate))
                        yield return candidate;
                }

                var libraryFoldersVdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(libraryFoldersVdf))
                    continue;

                foreach (var library in SteamLibraryVdf.ReadLibraryPaths(libraryFoldersVdf))
                {
                    if (!library.Contains(":\\", StringComparison.Ordinal))
                        continue;

                    foreach (var name in DustFolderNames)
                    {
                        var candidate = Path.Combine(library, "steamapps", "common", name);
                        if (Directory.Exists(candidate) && seen.Add(candidate))
                            yield return candidate;
                    }
                }
            }
        }

        private static IEnumerable<string> GetGogPaths() =>
            FindGameInLocations(
                UserLocations(
                        (Environment.SpecialFolder.ProgramFilesX86, @"GOG Galaxy\Games"),
                        (Environment.SpecialFolder.ProgramFiles, @"GOG Galaxy\Games"),
                        (Environment.SpecialFolder.LocalApplicationData, @"GOG.com\Galaxy\Games"))
                    .Concat(DriveLocations("GOG Games", @"Games\GOGGames")));

        private static IEnumerable<string> GetHumblePaths() =>
            FindGameInLocations(
                UserLocations(
                        (Environment.SpecialFolder.ProgramFilesX86, "Humble Bundle"),
                        (Environment.SpecialFolder.ProgramFiles, "Humble Bundle"))
                    .Concat(DriveLocations("Humble Bundle")));

        private static IEnumerable<string> FindGameInLocations(IEnumerable<string> locations)
        {
            foreach (var location in locations.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                foreach (var name in DustFolderNames)
                {
                    var candidate = Path.Combine(location, name);
                    if (Directory.Exists(candidate))
                        yield return candidate;
                }
            }
        }

        private const int MaxSearchDepth = 8;

        private static readonly HashSet<string> SkippedSearchDirectories = new(StringComparer.OrdinalIgnoreCase)
        {
            "WindowsApps", "node_modules", ".git", "Temp", "cache", "Cache"
        };

        private static IEnumerable<string> SearchForDustFolders()
        {
            var searchLocations = UserRoots()
                .Concat(DriveLocations("Games", @"Program Files\Games", @"Program Files (x86)\Games"))
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var location in searchLocations.Where(Directory.Exists))
            {
                var pending = new Stack<(string Path, int Depth)>();
                pending.Push((location, 0));

                while (pending.Count > 0)
                {
                    var (current, depth) = pending.Pop();
                    List<string> children;
                    try
                    {
                        children = Directory.EnumerateDirectories(
                                current,
                                "*",
                                new EnumerationOptions
                                {
                                    IgnoreInaccessible = true,
                                    RecurseSubdirectories = false
                                })
                            .ToList();
                    }
                    catch
                    {
                        continue;
                    }

                    foreach (var child in children)
                    {
                        var folderName = Path.GetFileName(child);
                        if (SkippedSearchDirectories.Contains(folderName))
                            continue;

                        bool isReparsePoint;
                        try
                        {
                            isReparsePoint =
                                (File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0;
                        }
                        catch
                        {
                            continue;
                        }

                        if (DustFolderNames.Any(name =>
                                folderName.Equals(name, StringComparison.OrdinalIgnoreCase))
                            && AsherPaths.IsValidGameFolder(child))
                        {
                            yield return child;
                        }

                        if (!isReparsePoint && depth < MaxSearchDepth)
                            pending.Push((child, depth + 1));
                    }
                }
            }
        }

        private static IEnumerable<string> FindAsherInstalledFolders()
        {
            foreach (var steamRoot in GetSteamLibraryRoots())
            {
                var commonPath = Path.Combine(steamRoot, "steamapps", "common");
                if (!Directory.Exists(commonPath))
                    continue;

                foreach (var folderName in DustFolderNames)
                {
                    var candidate = Path.Combine(commonPath, folderName);
                    if (AsherPaths.IsAsherInstalledIn(candidate))
                        yield return candidate;
                }
            }
        }

        private static IEnumerable<string> GetSteamLibraryRoots()
        {
            foreach (var steamPath in GetSteamLocations().Where(Directory.Exists))
            {
                yield return steamPath;

                var libraryFoldersVdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(libraryFoldersVdf))
                    continue;

                foreach (var library in SteamLibraryVdf.ReadLibraryPaths(libraryFoldersVdf))
                {
                    if (library.Contains(":\\", StringComparison.Ordinal))
                        yield return library;
                }
            }
        }

        private static IEnumerable<string> GetSteamLocations() =>
            UserLocations(
                    (Environment.SpecialFolder.ProgramFilesX86, "Steam"),
                    (Environment.SpecialFolder.ProgramFiles, "Steam"))
                .Concat(DriveLocations("Steam"))
                .Distinct(StringComparer.OrdinalIgnoreCase);

        private static IEnumerable<string> UserLocations(
            params (Environment.SpecialFolder Folder, string RelativePath)[] entries)
        {
            foreach (var (folder, relativePath) in entries)
            {
                var root = Environment.GetFolderPath(folder);
                if (!string.IsNullOrWhiteSpace(root))
                    yield return Path.Combine(root, relativePath);
            }
        }

        private static IEnumerable<string> UserRoots()
        {
            foreach (var folder in new[]
                     {
                         Environment.SpecialFolder.ProgramFilesX86,
                         Environment.SpecialFolder.ProgramFiles,
                         Environment.SpecialFolder.LocalApplicationData
                     })
            {
                var root = Environment.GetFolderPath(folder);
                if (!string.IsNullOrWhiteSpace(root))
                    yield return root;
            }
        }

        private static IEnumerable<string> DriveLocations(params string[] relativePaths)
        {
            foreach (var root in GetFixedDriveRoots())
            {
                foreach (var relativePath in relativePaths)
                    yield return Path.Combine(root, relativePath);
            }
        }

        private static IEnumerable<string> GetFixedDriveRoots()
        {
            DriveInfo[] drives;
            try
            {
                drives = DriveInfo.GetDrives();
            }
            catch
            {
                yield break;
            }

            foreach (var drive in drives)
            {
                var isFixed = false;
                try
                {
                    isFixed = drive.DriveType == DriveType.Fixed && drive.IsReady;
                }
                catch
                {
                    // Unreadable drive: skip it.
                }

                if (isFixed)
                    yield return drive.RootDirectory.FullName;
            }
        }
    }
}
