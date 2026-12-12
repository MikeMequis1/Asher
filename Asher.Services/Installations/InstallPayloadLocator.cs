using System.Collections.Generic;
using System.IO;
using Asher.Core;
using Asher.Services.Interfaces;

namespace Asher.Services.Installations
{
    /// <summary>
    /// Resolves the install payload once, so the installer and the opt-in module installer read from
    /// the same places instead of keeping two candidate lists in sync.
    /// </summary>
    public static class InstallPayloadLocator
    {
        /// <summary>Directories that may hold the payload next to the running host.</summary>
        public static IEnumerable<string> GetPayloadRootCandidates()
        {
            var baseDirectory = AsherPaths.GetAppBaseDirectory();
            yield return baseDirectory;
            yield return Path.Combine(baseDirectory, AsherPaths.HostInstallPayloadFolderName);
        }

        /// <summary>Directories that may hold runtime files / default mods for an installation.</summary>
        public static IEnumerable<string> GetRuntimeSourceCandidates(string gameFolderPath)
        {
            foreach (var root in GetPayloadRootCandidates())
                yield return root;

            if (!string.IsNullOrWhiteSpace(gameFolderPath))
                yield return AsherPaths.GetRuntimeFolderPath(gameFolderPath);
        }

        /// <summary>
        /// Default-mods folders in the same order the installer already uses. A module found in the
        /// first matching folder wins; nothing is copied from an arbitrary location.
        /// </summary>
        public static IEnumerable<string> GetDefaultModsCandidates(
            string gameFolderPath,
            IRuntimeDeployment deployment)
        {
            foreach (var root in GetRuntimeSourceCandidates(gameFolderPath))
            {
                foreach (var folderName in deployment.DefaultModsSourceFolderNames)
                    yield return Path.Combine(root, folderName);
            }
        }

        /// <summary>Finds a payload file by name inside the known candidate folders.</summary>
        public static string? FindPayloadFile(IEnumerable<string> folders, string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return null;

            foreach (var folder in folders)
            {
                var candidate = Path.Combine(folder, fileName);
                if (File.Exists(candidate))
                    return candidate;
            }

            return null;
        }
    }
}
