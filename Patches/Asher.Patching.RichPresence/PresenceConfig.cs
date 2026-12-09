using System;
using System.IO;

namespace Asher.Patching.RichPresence
{
    internal sealed class PresenceConfig
    {
        public static PresenceConfig Default { get; } = new PresenceConfig();

        public bool Enabled { get; private set; } = true;
        public string Language { get; private set; } = "en-US";
        public bool ShowRegion { get; private set; } = true;
        public bool ShowLevel { get; private set; } = true;
        public bool ShowProgress { get; private set; }
        public bool ShowGold { get; private set; }
        public bool ShowQuests { get; private set; }
        public bool ShowTimer { get; private set; } = true;

        public PresenceOptions ToOptions() =>
            new(ShowRegion, ShowLevel, ShowProgress, ShowGold, ShowQuests, ShowTimer);

        /// <summary>
        /// Reads the gameplay config. A missing file is a valid default; a read or parse failure
        /// is reported so the caller can keep the last known-good configuration.
        /// </summary>
        internal static PresenceConfigLoadResult Load(
            string gameFolder,
            Func<string, GameplayConfig?> deserialize)
        {
            var path = Path.Combine(
                gameFolder,
                "Asher",
                "Mods",
                "config",
                "gameplay.json");

            if (!File.Exists(path))
                return PresenceConfigLoadResult.Ok(Default);

            try
            {
                var json = File.ReadAllText(path);
                return Parse(json, deserialize);
            }
            catch (Exception ex)
            {
                return PresenceConfigLoadResult.Failed(ex.Message);
            }
        }

        internal static PresenceConfigLoadResult Parse(
            string json,
            Func<string, GameplayConfig?> deserialize)
        {
            try
            {
                var raw = deserialize(json);
                if (raw == null)
                    return PresenceConfigLoadResult.Failed("empty configuration");

                return PresenceConfigLoadResult.Ok(FromRaw(raw));
            }
            catch (Exception ex)
            {
                return PresenceConfigLoadResult.Failed(ex.Message);
            }
        }

        private static PresenceConfig FromRaw(GameplayConfig raw) => new PresenceConfig
        {
            Enabled = raw.RichPresenceEnabled ?? true,
            Language = string.IsNullOrWhiteSpace(raw.UiLanguage)
                ? string.IsNullOrWhiteSpace(raw.Language) ? "en-US" : raw.Language!
                : raw.UiLanguage!,
            ShowRegion = raw.RichPresenceShowRegion ?? true,
            ShowLevel = raw.RichPresenceShowLevel ?? true,
            ShowProgress = raw.RichPresenceShowProgress ?? false,
            ShowGold = raw.RichPresenceShowGold ?? false,
            ShowQuests = raw.RichPresenceShowQuests ?? false,
            ShowTimer = raw.RichPresenceShowTimer ?? true
        };

        public sealed class GameplayConfig
        {
            public bool? RichPresenceEnabled { get; set; }
            public string? RichPresencePreset { get; set; }
            public bool? RichPresenceShowRegion { get; set; }
            public bool? RichPresenceShowLevel { get; set; }
            public bool? RichPresenceShowProgress { get; set; }
            public bool? RichPresenceShowGold { get; set; }
            public bool? RichPresenceShowQuests { get; set; }
            public bool? RichPresenceShowTimer { get; set; }
            public string? Language { get; set; }
            public string? UiLanguage { get; set; }
        }
    }

    internal readonly struct PresenceConfigLoadResult
    {
        private PresenceConfigLoadResult(bool success, PresenceConfig config, string? error)
        {
            Success = success;
            Config = config;
            Error = error;
        }

        public bool Success { get; }
        public PresenceConfig Config { get; }
        public string? Error { get; }

        public static PresenceConfigLoadResult Ok(PresenceConfig config) =>
            new(true, config, null);

        public static PresenceConfigLoadResult Failed(string? error) =>
            new(false, PresenceConfig.Default, error);
    }
}
