using Asher.Core.Installations;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Core.Shortcuts;
using Newtonsoft.Json;
using System.IO;

namespace Asher.Core
{
    /// <summary>
    /// Configurações do Asher persistidas em arquivo JSON
    /// </summary>
    public class AsherSettings
    {
        private static string AppDataSettingsPath => Path.Combine(
            AsherPaths.GetConfigDirectory(),
            AsherPaths.SettingsFileName
        );

        public string GameFolderPath { get; set; } = string.Empty;
        public List<GameInstallation> Installations { get; set; } = new();

        /// <summary>Persistent staging profiles derived from GOG installations.</summary>
        public List<StagingProfile> StagingProfiles { get; set; } = new();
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
            SaveToPath(AppDataSettingsPath);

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

        private static IEnumerable<string> GetSettingsLoadOrder()
        {
            if (AsherPaths.ConfigDirectoryOverride != null)
            {
                // Isolated mode: read only the explicit directory, never the real user profile
                // or the game-relative legacy manager settings.
                yield return AppDataSettingsPath;
                yield break;
            }

            yield return AsherPaths.GetLocalSettingsPath();
            yield return AppDataSettingsPath;

            var legacyPath = TryGetLegacyManagerSettingsPath();
            if (legacyPath != null)
                yield return legacyPath;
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
                return JsonConvert.DeserializeObject<AsherSettings>(json);
            }
            catch
            {
                return null;
            }
        }

        private void SaveToPath(string path)
        {
            try
            {
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                    Directory.CreateDirectory(directory);

                var json = JsonConvert.SerializeObject(this, Formatting.Indented);
                File.WriteAllText(path, json);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Erro ao salvar settings em {path}: {ex.Message}");
            }
        }
    }
}

