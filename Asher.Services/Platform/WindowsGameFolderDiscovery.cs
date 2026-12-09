using Asher.Core;
using Asher.Services.Interfaces;

namespace Asher.Services.Platform
{
    /// <summary>
    /// Windows discovery: fixed Steam/GOG/Humble roots, libraryfolders.vdf parsing,
    /// an Asher-installed scan, then a bounded brute-force search. Every source enumerates
    /// all matches so the manager can register more than one installation.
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
            FindGameInLocations(new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"GOG Galaxy\Games"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"GOG Galaxy\Games"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"GOG.com\Galaxy\Games"),
                @"C:\GOG Games",
                @"D:\GOG Games",
                @"C:\Games\GOGGames",
                @"D:\Games\GOGGames",
                @"E:\Games\GOGGames"
            });

        private static IEnumerable<string> GetHumblePaths() =>
            FindGameInLocations(new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Humble Bundle"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Humble Bundle"),
                @"C:\Humble Bundle",
                @"D:\Humble Bundle"
            });

        private static IEnumerable<string> FindGameInLocations(string[] locations)
        {
            foreach (var location in locations.Where(Directory.Exists))
            {
                foreach (var name in DustFolderNames)
                {
                    var candidate = Path.Combine(location, name);
                    if (Directory.Exists(candidate))
                        yield return candidate;
                }
            }
        }

        private static IEnumerable<string> SearchForDustFolders()
        {
            var searchLocations = new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"C:\Games",
                @"D:\Games",
                @"E:\Games",
                @"C:\Program Files (x86)\Games",
                @"C:\Program Files\Games"
            };

            foreach (var location in searchLocations.Where(Directory.Exists))
            {
                IEnumerable<string> folders;
                try
                {
                    folders = Directory.GetDirectories(location, "*", SearchOption.AllDirectories);
                }
                catch
                {
                    continue;
                }

                foreach (var folder in folders)
                {
                    var folderName = Path.GetFileName(folder);
                    if (DustFolderNames.Any(name => folderName.Equals(name, StringComparison.OrdinalIgnoreCase))
                        && AsherPaths.IsValidGameFolder(folder))
                    {
                        yield return folder;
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

        private static string[] GetSteamLocations() =>
            new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"),
                @"C:\Steam",
                @"D:\Steam",
                @"E:\Steam"
            };
    }
}
