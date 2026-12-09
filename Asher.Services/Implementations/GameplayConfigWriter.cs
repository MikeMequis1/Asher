using Asher.Core;
using Asher.Core.Shortcuts;
using Newtonsoft.Json;

namespace Asher.Services.Implementations
{
    /// <summary>
    /// Writes the mod-facing gameplay configuration consumed by the Language Switcher and
    /// Fullscreen Switch mods. The mods run inside the game process and cannot read the manager
    /// settings, so the manager mirrors the relevant fields into the game folder before launch.
    /// </summary>
    public static class GameplayConfigWriter
    {
        public const string ConfigFolderName = "config";
        public const string ConfigFileName = "gameplay.json";
        public const string DefaultFullscreenShortcut = ShortcutPolicy.DefaultShortcut;

        public static string GetConfigPath(string gameFolderPath) =>
            Path.Combine(
                AsherPaths.GetModsFolderPath(gameFolderPath),
                ConfigFolderName,
                ConfigFileName);

        public static void Write(string gameFolderPath, AsherSettings settings)
        {
            if (string.IsNullOrWhiteSpace(gameFolderPath) || !Directory.Exists(gameFolderPath))
                return;

            try
            {
                var configPath = GetConfigPath(gameFolderPath);
                var directory = Path.GetDirectoryName(configPath);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                var payload = new GameplayConfig
                {
                    LanguageEnabled = settings.GameLanguageEnabled,
                    Language = settings.GameLanguage ?? string.Empty,
                    UiLanguage = settings.Language ?? "en-US",
                    FullscreenShortcutEnabled = settings.FullscreenShortcutEnabled,
                    FullscreenShortcut = string.IsNullOrWhiteSpace(settings.FullscreenShortcut)
                        ? DefaultFullscreenShortcut
                        : settings.FullscreenShortcut,
                    RichPresenceEnabled = settings.RichPresenceEnabled,
                    RichPresencePreset = settings.RichPresencePreset,
                    RichPresenceShowRegion = settings.RichPresenceShowRegion,
                    RichPresenceShowLevel = settings.RichPresenceShowLevel,
                    RichPresenceShowProgress = settings.RichPresenceShowProgress,
                    RichPresenceShowGold = settings.RichPresenceShowGold,
                    RichPresenceShowQuests = settings.RichPresenceShowQuests,
                    RichPresenceShowTimer = settings.RichPresenceShowTimer
                };

                File.WriteAllText(configPath, JsonConvert.SerializeObject(payload, Formatting.Indented));
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"[asher] gameplay config write failed: {ex.Message}");
            }
        }

        private sealed class GameplayConfig
        {
            public bool LanguageEnabled { get; set; }
            public string Language { get; set; } = string.Empty;
            public string UiLanguage { get; set; } = "en-US";
            public bool FullscreenShortcutEnabled { get; set; }
            public string FullscreenShortcut { get; set; } = DefaultFullscreenShortcut;
            public bool RichPresenceEnabled { get; set; } = true;
            public string RichPresencePreset { get; set; } = "standard";
            public bool RichPresenceShowRegion { get; set; } = true;
            public bool RichPresenceShowLevel { get; set; } = true;
            public bool RichPresenceShowProgress { get; set; }
            public bool RichPresenceShowGold { get; set; }
            public bool RichPresenceShowQuests { get; set; }
            public bool RichPresenceShowTimer { get; set; } = true;
        }
    }
}
