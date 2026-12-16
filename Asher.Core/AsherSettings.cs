using Asher.Core.Installations;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Core.Shortcuts;
using Newtonsoft.Json;

namespace Asher.Core
{
    /// <summary>
    /// Configurações do Asher persistidas em arquivo JSON
    /// </summary>
    public class AsherSettings
    {
        private static string AppDataSettingsPath => AsherPaths.GetUserSettingsPath();

        public string GameFolderPath { get; set; } = string.Empty;
        public List<GameInstallation> Installations { get; set; } = new();

        /// <summary>Persistent staging profiles derived from GOG installations.</summary>
        public List<StagingProfile> StagingProfiles { get; set; } = new();

        /// <summary>Default folder for new staging copies (empty = Asher app data Staging).</summary>
        public string StagingRootPath { get; set; } = string.Empty;

        /// <summary>Complete-uninstall operations awaiting completion or retry.</summary>
        public List<PendingCompleteUninstall> PendingUninstalls { get; set; } = new();
        public string ActiveInstallationId { get; set; } = string.Empty;
        public bool IsInstalled { get; set; }
        public DateTime? InstallationDate { get; set; }
        public string GameVersion { get; set; } = string.Empty;
        public bool FirstRun { get; set; } = true;
        public string Language { get; set; } = "en-US";
        public bool AutoLaunchEnabled { get; set; } = true;
        public bool BackupEnabled { get; set; } = true;
        public string Theme { get; set; } = "Light";
        public bool CheckForUpdatesEnabled { get; set; } = true;

        /// <summary>Language forced by the Language Switcher mod (empty = system language).</summary>
        public string GameLanguage { get; set; } = string.Empty;

        /// <summary>Enables the Language Switcher mod.</summary>
        public bool GameLanguageEnabled { get; set; }

        /// <summary>Keyboard shortcut handled by the Fullscreen Switch mod, e.g. "Alt+Enter".</summary>
        public string FullscreenShortcut { get; set; } = ShortcutPolicy.DefaultShortcut;

        /// <summary>Enables the Fullscreen Switch shortcut.</summary>
        public bool FullscreenShortcutEnabled { get; set; } = true;

        /// <summary>Enables Discord Rich Presence for the active installation.</summary>
        public bool RichPresenceEnabled { get; set; } = true;

        /// <summary>UI preset: minimal, standard, detailed or custom.</summary>
        public string RichPresencePreset { get; set; } = "standard";

        public bool RichPresenceShowRegion { get; set; } = true;
        public bool RichPresenceShowLevel { get; set; } = true;
        public bool RichPresenceShowProgress { get; set; }
        public bool RichPresenceShowGold { get; set; }
        public bool RichPresenceShowQuests { get; set; }
        public bool RichPresenceShowTimer { get; set; } = true;

        public static AsherSettings Load()
        {
            foreach (var path in GetSettingsLoadOrder())
            {
                var settings = TryLoadFrom(path);
                if (settings != null)
                {
                    InstallationCatalog.Normalize(settings);
                    return settings;
                }
            }

            return new AsherSettings();
        }

        public void Save()
        {
            InstallationCatalog.Normalize(this);

            // Explicit isolation: --data-dir replaces both the user-profile settings path and the
            // app-local mirror. Nothing is written to %APPDATA% in this mode.
            if (AsherPaths.ConfigDirectoryOverride != null)
            {
                SaveToPath(Path.Combine(AsherPaths.GetConfigDirectory(), AsherPaths.SettingsFileName));
                return;
            }

            SaveToPath(AppDataSettingsPath);

            // Portable/mirror mode is not a data-isolation mechanism: it writes an additional copy
            // next to the host executable while the user-profile copy above remains authoritative.
            var localPath = AsherPaths.GetLocalSettingsPath();
            if (string.Equals(localPath, AppDataSettingsPath, StringComparison.OrdinalIgnoreCase))
                return;

            if (ShouldWritePortableSettings(PlatformInfo.Current, AsherPaths.GetAppBaseDirectory()))
                SaveToPath(localPath);
        }

        internal static bool ShouldWritePortableSettings(IPlatformInfo platform, string appBaseDirectory)
        {
            if (platform.WritesPortableSettings)
                return true;

            return File.Exists(Path.Combine(appBaseDirectory, AsherPaths.PortableMarkerFileName));
        }

        public void MarkAsInstalled(string gameFolderPath, string gameVersion)
        {
            InstallationCatalog.MarkInstalled(
                this,
                gameFolderPath,
                gameVersion,
                PlatformInfo.Current);
            FirstRun = false;
            Save();
        }

        public void MarkAsUninstalled()
        {
            InstallationCatalog.MarkUninstalled(this, GameFolderPath);
            Save();
        }

        public void Clear()
        {
            Installations.Clear();
            ActiveInstallationId = string.Empty;
            GameFolderPath = string.Empty;
            IsInstalled = false;
            InstallationDate = null;
            GameVersion = string.Empty;
            FirstRun = true;
            Save();
        }

        private static IEnumerable<string> GetSettingsLoadOrder() =>
            BuildSettingsLoadOrder(
                AppDataSettingsPath,
                AsherPaths.GetLocalSettingsPath(),
                TryGetLegacyManagerSettingsPath(),
                AsherPaths.ConfigDirectoryOverride != null);

        /// <summary>
        /// The user-profile settings are authoritative; the executable-adjacent mirror is only a
        /// fallback (and omitted in explicit --data-dir isolation).
        /// </summary>
        internal static IReadOnlyList<string> BuildSettingsLoadOrder(
            string appDataSettingsPath,
            string? localSettingsPath,
            string? legacyPath,
            bool isolated)
        {
            var order = new List<string> { appDataSettingsPath };
            if (isolated)
                return order;

            if (!string.IsNullOrWhiteSpace(localSettingsPath)
                && !string.Equals(localSettingsPath, appDataSettingsPath, StringComparison.OrdinalIgnoreCase))
                order.Add(localSettingsPath);
            if (!string.IsNullOrWhiteSpace(legacyPath))
                order.Add(legacyPath);
            return order;
        }

        private static string? TryGetLegacyManagerSettingsPath()
        {
            var gameFolder = AsherPaths.TryGetGameFolderFromManagerLocation();
            if (string.IsNullOrWhiteSpace(gameFolder))
                return null;

            var path = Path.Combine(
                AsherPaths.GetManagerFolderPath(gameFolder),
                AsherPaths.SettingsFileName);

            return File.Exists(path) ? path : null;
        }

        private static AsherSettings? TryLoadFrom(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return null;

                var json = File.ReadAllText(path);
                var settings = JsonConvert.DeserializeObject<AsherSettings>(json);
                if (settings != null)
                    return settings;

                PreserveUnreadableSettings(path);
                return null;
            }
            catch (Exception ex)
            {
                PreserveUnreadableSettings(path);
                Console.Error.WriteLine($"Settings não puderam ser lidos em {path}: {ex.Message}");
                return null;
            }
        }

        private static void PreserveUnreadableSettings(string path)
        {
            try
            {
                if (!File.Exists(path))
                    return;

                var preserved = path + ".corrupt-" + DateTime.UtcNow.ToString("yyyyMMddHHmmssfff");
                File.Move(path, preserved);
            }
            catch
            {
                // Best effort: defaults still allow the manager to start.
            }
        }

        private void SaveToPath(string path)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            var json = JsonConvert.SerializeObject(this, Formatting.Indented);
            var temporaryPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, json);
                File.Move(temporaryPath, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }
    }
}

