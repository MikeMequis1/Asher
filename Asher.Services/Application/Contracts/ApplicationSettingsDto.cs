namespace Asher.Services.Application.Contracts
{
    public sealed class ApplicationSettingsDto
    {
        public string GameFolderPath { get; set; } = string.Empty;
        public bool IsInstalled { get; set; }
        public DateTime? InstallationDate { get; set; }
        public string GameVersion { get; set; } = string.Empty;
        public bool FirstRun { get; set; } = true;
        public string Language { get; set; } = "en-US";
        public bool AutoLaunchEnabled { get; set; } = true;
        public bool BackupEnabled { get; set; } = true;
        public string Theme { get; set; } = "Light";
        public bool CheckForUpdatesEnabled { get; set; } = true;
        public string GameLanguage { get; set; } = string.Empty;
        public bool GameLanguageEnabled { get; set; }
        public string FullscreenShortcut { get; set; } = "Alt+Enter";
        public bool FullscreenShortcutEnabled { get; set; } = true;
        public string StagingRootPath { get; set; } = string.Empty;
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
