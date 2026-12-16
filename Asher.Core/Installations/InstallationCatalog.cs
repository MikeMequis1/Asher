using System.Security.Cryptography;
using System.Text;
using Asher.Core.Models;
using Asher.Core.Platform;

namespace Asher.Core.Installations
{
    /// <summary>
    /// Pure catalog operations over <see cref="AsherSettings"/>. Called on load/save and by tests;
    /// no service or UI types leak in here.
    /// </summary>
    public static class InstallationCatalog
    {
        public static StringComparer GetComparer(PlatformKind kind) =>
            kind == PlatformKind.Windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return string.Empty;

            try
            {
                var fullPath = Path.GetFullPath(path);
                try
                {
                    var target = new DirectoryInfo(fullPath).ResolveLinkTarget(returnFinalTarget: true);
                    if (target != null)
                        fullPath = Path.GetFullPath(target.FullName);
                }
                catch
                {
                    // Unresolvable link or missing folder: keep the canonical path.
                }

                return fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                // Invalid path characters: keep it as written so one bad entry cannot break
                // settings loading.
                return path.Trim();
            }
        }

        public static bool PathsEqual(string left, string right, StringComparer comparer) =>
            !string.IsNullOrWhiteSpace(left)
            && !string.IsNullOrWhiteSpace(right)
            && comparer.Equals(NormalizePath(left), NormalizePath(right));

        /// <summary>
        /// Migrates the legacy single path, removes empty/duplicate entries, generates missing ids,
        /// restores a valid active id and mirrors <see cref="AsherSettings.GameFolderPath"/>.
        /// </summary>
        public static void Normalize(AsherSettings settings, StringComparer? comparer = null)
        {
            comparer ??= GetComparer(PlatformInfo.Current.Kind);
            settings.Installations ??= new List<GameInstallation>();

            var keptByPath = new Dictionary<string, GameInstallation>(comparer);
            var deduped = new List<GameInstallation>();
            var activeId = settings.ActiveInstallationId;

            foreach (var installation in settings.Installations)
            {
                if (installation == null || string.IsNullOrWhiteSpace(installation.Path))
                    continue;

                installation.Path = NormalizePath(installation.Path);
                if (string.IsNullOrWhiteSpace(installation.Id))
                    installation.Id = CreateLegacyId(installation.Path);
                if (string.IsNullOrWhiteSpace(installation.DisplayName))
                    installation.DisplayName = InstallationInspector.GetDisplayName(installation.Path);

                if (keptByPath.TryGetValue(installation.Path, out var kept))
                {
                    if (string.Equals(installation.Id, activeId, StringComparison.Ordinal))
                        activeId = kept.Id;
                    continue;
                }

                keptByPath[installation.Path] = installation;
                deduped.Add(installation);
            }

            settings.Installations = deduped;

            if (settings.Installations.Count == 0 && !string.IsNullOrWhiteSpace(settings.GameFolderPath))
            {
                var migrated = CreateLegacy(settings.GameFolderPath);
                settings.Installations.Add(migrated);
                activeId = migrated.Id;
            }

            var active = settings.Installations.FirstOrDefault(i => i.Id == activeId)
                         ?? settings.Installations.FirstOrDefault();

            settings.ActiveInstallationId = active?.Id ?? string.Empty;
            if (active != null)
                settings.GameFolderPath = active.Path;
        }

        public static GameInstallation? FindActive(AsherSettings settings) =>
            settings.Installations?.FirstOrDefault(i => i.Id == settings.ActiveInstallationId);

        public static GameInstallation? FindByPath(AsherSettings settings, string path)
        {
            if (settings.Installations == null || string.IsNullOrWhiteSpace(path))
                return null;

            var comparer = GetComparer(PlatformInfo.Current.Kind);
            return settings.Installations.FirstOrDefault(i => PathsEqual(i.Path, path, comparer));
        }

        /// <summary>
        /// Registers or updates the installation for <paramref name="path"/> and makes it active.
        /// </summary>
        public static GameInstallation MarkInstalled(
            AsherSettings settings,
            string path,
            string version,
            IPlatformInfo platform,
            string sourceHint = "Manual")
        {
            Normalize(settings);

            var installation = FindByPath(settings, path);
            if (installation == null)
            {
                installation = InstallationInspector.Create(path, sourceHint, platform);
                settings.Installations.Add(installation);
            }
            else if (!string.IsNullOrWhiteSpace(version))
                installation.Version = version;

            settings.ActiveInstallationId = installation.Id;
            settings.GameFolderPath = installation.Path;
            installation.AsherState = InstallationInspector.GetAsherState(installation.Path, platform);
            installation.AsherVersion = InstallationInspector.DetectAsherVersion(installation.Path);
            settings.IsInstalled = string.Equals(installation.AsherState, "installed", StringComparison.OrdinalIgnoreCase);
            settings.FirstRun = false;
            settings.InstallationDate = settings.IsInstalled ? DateTime.Now : null;
            settings.GameVersion = version ?? string.Empty;
            Normalize(settings);
            return installation;
        }

        public static void MarkUninstalled(AsherSettings settings, string path)
        {
            Normalize(settings);

            var installation = FindByPath(settings, path);
            if (installation == null)
                return;

            // Safe uninstall removes Asher from the game folder but keeps the registration so the
            // installation remains visible and can be repaired or reinstalled.
            installation.AsherState = "notInstalled";
            installation.AsherVersion = string.Empty;

            if (installation.Id == settings.ActiveInstallationId)
            {
                settings.IsInstalled = false;
                settings.InstallationDate = null;
            }

            Normalize(settings);
        }

        private static GameInstallation CreateLegacy(string path)
        {
            var normalized = NormalizePath(path);
            var installation = InstallationInspector.Create(
                normalized,
                "Settings",
                PlatformInfo.Current,
                DateTime.Now);

            installation.Id = CreateLegacyId(normalized);
            return installation;
        }

        /// <summary>Deterministic path-derived id used when no catalog id is available.</summary>
        public static string CreatePathId(string path)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(NormalizePath(path).ToLowerInvariant()));
            return "path-" + Convert.ToHexString(bytes)[..16].ToLowerInvariant();
        }

        private static string CreateLegacyId(string path)
        {
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(path.ToLowerInvariant()));
            return "legacy-" + Convert.ToHexString(bytes)[..16].ToLowerInvariant();
        }
    }
}
