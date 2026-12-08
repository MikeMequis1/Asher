using Asher.Core;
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
        public const string DefaultFullscreenShortcut = "Alt+Enter";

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
                    FullscreenShortcutEnabled = settings.FullscreenShortcutEnabled,
                    FullscreenShortcut = string.IsNullOrWhiteSpace(settings.FullscreenShortcut)
                        ? DefaultFullscreenShortcut
                        : settings.FullscreenShortcut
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
            public bool FullscreenShortcutEnabled { get; set; }
            public string FullscreenShortcut { get; set; } = DefaultFullscreenShortcut;
        }
    }
}
