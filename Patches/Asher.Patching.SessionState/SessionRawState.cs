using System;

namespace Asher.Patching.SessionState
{
    /// <summary>Raw, game-shaped values read once per sample. All values are optional.</summary>
    internal sealed class SessionRawState
    {
        public int? GameMode { get; set; }
        public string? MapPath { get; set; }
        public string? RegionName { get; set; }
        public string? RegionDisplayName { get; set; }

        public int? CurrentHealth { get; set; }
        public int? MaximumHealth { get; set; }
        public float? LifeBarPercent { get; set; }

        public int? Level { get; set; }
        public int? Experience { get; set; }
        public int? ExperienceToNextLevel { get; set; }
        public int? SkillPoints { get; set; }
        public int? Gold { get; set; }
        public float? Completion { get; set; }
        public double? SavePlayTimeSeconds { get; set; }

        public bool? IsPaused { get; set; }
        public int? InventoryState { get; set; }
        public int? MenuMode { get; set; }
        public int? DialogueState { get; set; }
        public int? PlayerLifeState { get; set; }

        public int? CurrentEvent { get; set; }
        public int? CurrentSideEvent { get; set; }
        public bool? HasActiveEvent { get; set; }
        public int? ActiveQuestCount { get; set; }
        public int? CompletedQuestCount { get; set; }
    }

    internal interface ISessionStateReader
    {
        SessionRawState? Read();
    }

    internal interface ISessionClock
    {
        TimeSpan Elapsed { get; }
    }

    internal sealed class StopwatchSessionClock : ISessionClock
    {
        private static readonly System.Diagnostics.Stopwatch Watch =
            System.Diagnostics.Stopwatch.StartNew();

        public TimeSpan Elapsed => Watch.Elapsed;
    }
}
