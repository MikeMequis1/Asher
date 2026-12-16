using System;

namespace Asher.SDK.Session
{
    /// <summary>
    /// Immutable, game-independent view of the current Dust session.
    /// Nullable values mean "unknown/unavailable"; zero is a real value.
    /// </summary>
    public sealed class SessionSnapshot
    {
        public static readonly SessionSnapshot Unavailable = new Builder { IsAvailable = false }.Build();

        public bool IsAvailable { get; private set; }
        public SessionGameMode GameMode { get; private set; }
        public bool IsInGameplay { get; private set; }
        public bool IsPaused { get; private set; }
        public bool IsInMenu { get; private set; }
        public bool IsInventoryOpen { get; private set; }
        public bool IsInDialogue { get; private set; }

        public string? RegionName { get; private set; }
        public string? RegionDisplayName { get; private set; }
        public string? MapPath { get; private set; }

        public int? CurrentHealth { get; private set; }
        public int? MaximumHealth { get; private set; }
        public double? HealthPercentage { get; private set; }
        public int? Level { get; private set; }
        public int? Experience { get; private set; }
        public int? ExperienceToNextLevel { get; private set; }
        public int? SkillPoints { get; private set; }
        public int? Gold { get; private set; }
        public double? CompletionPercentage { get; private set; }

        public int? PlayerLifeState { get; private set; }
        public int? CurrentEvent { get; private set; }
        public int? CurrentSideEvent { get; private set; }
        public bool? HasActiveEvent { get; private set; }
        public int? ActiveQuestCount { get; private set; }
        public int? CompletedQuestCount { get; private set; }

        /// <summary>Wall-clock duration since the current play session started.</summary>
        public TimeSpan? SessionDuration { get; private set; }

        /// <summary>Accumulated time classified as active gameplay in this session.</summary>
        public TimeSpan? GameplayDuration { get; private set; }

        /// <summary>Total play time stored in the current save (Stats.gameClock).</summary>
        public TimeSpan? SavePlayTime { get; private set; }

        private SessionSnapshot(Builder source)
        {
            IsAvailable = source.IsAvailable;
            GameMode = source.GameMode;
            IsInGameplay = source.IsInGameplay;
            IsPaused = source.IsPaused;
            IsInMenu = source.IsInMenu;
            IsInventoryOpen = source.IsInventoryOpen;
            IsInDialogue = source.IsInDialogue;
            RegionName = source.RegionName;
            RegionDisplayName = source.RegionDisplayName;
            MapPath = source.MapPath;
            CurrentHealth = source.CurrentHealth;
            MaximumHealth = source.MaximumHealth;
            HealthPercentage = source.HealthPercentage;
            Level = source.Level;
            Experience = source.Experience;
            ExperienceToNextLevel = source.ExperienceToNextLevel;
            SkillPoints = source.SkillPoints;
            Gold = source.Gold;
            CompletionPercentage = source.CompletionPercentage;
            PlayerLifeState = source.PlayerLifeState;
            CurrentEvent = source.CurrentEvent;
            CurrentSideEvent = source.CurrentSideEvent;
            HasActiveEvent = source.HasActiveEvent;
            ActiveQuestCount = source.ActiveQuestCount;
            CompletedQuestCount = source.CompletedQuestCount;
            SessionDuration = source.SessionDuration;
            GameplayDuration = source.GameplayDuration;
            SavePlayTime = source.SavePlayTime;
        }

        /// <summary>Mutable builder used by the provider to create immutable snapshots.</summary>
        public sealed class Builder
        {
            public bool IsAvailable { get; set; }
            public SessionGameMode GameMode { get; set; } = SessionGameMode.Unknown;
            public bool IsInGameplay { get; set; }
            public bool IsPaused { get; set; }
            public bool IsInMenu { get; set; }
            public bool IsInventoryOpen { get; set; }
            public bool IsInDialogue { get; set; }
            public string? RegionName { get; set; }
            public string? RegionDisplayName { get; set; }
            public string? MapPath { get; set; }
            public int? CurrentHealth { get; set; }
            public int? MaximumHealth { get; set; }
            public double? HealthPercentage { get; set; }
            public int? Level { get; set; }
            public int? Experience { get; set; }
            public int? ExperienceToNextLevel { get; set; }
            public int? SkillPoints { get; set; }
            public int? Gold { get; set; }
            public double? CompletionPercentage { get; set; }
            public int? PlayerLifeState { get; set; }
            public int? CurrentEvent { get; set; }
            public int? CurrentSideEvent { get; set; }
            public bool? HasActiveEvent { get; set; }
            public int? ActiveQuestCount { get; set; }
            public int? CompletedQuestCount { get; set; }
            public TimeSpan? SessionDuration { get; set; }
            public TimeSpan? GameplayDuration { get; set; }
            public TimeSpan? SavePlayTime { get; set; }

            public SessionSnapshot Build() => new SessionSnapshot(this);
        }
    }
}
