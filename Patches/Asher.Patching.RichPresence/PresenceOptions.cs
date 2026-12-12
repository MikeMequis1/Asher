namespace Asher.Patching.RichPresence
{
    /// <summary>What the user chose to expose in the second Discord line and timer.</summary>
    public sealed class PresenceOptions
    {
        public static PresenceOptions Standard { get; } = new();
        public static PresenceOptions Minimal { get; } = new(false, false, false, false, false, true);
        public static PresenceOptions Detailed { get; } = new(true, true, true, true, false, true);

        public PresenceOptions(
            bool showRegion = true,
            bool showLevel = true,
            bool showProgress = false,
            bool showGold = false,
            bool showQuests = false,
            bool showTimer = true)
        {
            ShowRegion = showRegion;
            ShowLevel = showLevel;
            ShowProgress = showProgress;
            ShowGold = showGold;
            ShowQuests = showQuests;
            ShowTimer = showTimer;
        }

        public bool ShowRegion { get; }
        public bool ShowLevel { get; }
        public bool ShowProgress { get; }
        public bool ShowGold { get; }
        public bool ShowQuests { get; }
        public bool ShowTimer { get; }
    }
}
