using Asher.SDK.Session;
using System;
using System.Collections.Generic;

namespace Asher.Patching.RichPresence
{
    /// <summary>
    /// Converts a validated session snapshot into a small, platform-independent presence.
    /// No Discord types are referenced here.
    /// </summary>
    public sealed class PresenceComposer
    {
        private const int MaxFieldLength = 128;

        public PresenceActivity? Compose(
            SessionSnapshot? snapshot,
            string? language,
            DateTimeOffset now,
            DateTimeOffset? sessionStart = null,
            PresenceOptions? options = null)
        {
            if (snapshot == null || !snapshot.IsAvailable)
                return null;

            options ??= PresenceOptions.Standard;

            var text = new PresenceText(language);
            var details = ResolveDetails(snapshot, text);
            var state = BuildState(snapshot, text, options);
            var start = options.ShowTimer
                ? sessionStart ?? ResolveStart(snapshot, now)
                : null;

            return new PresenceActivity(
                Truncate(details),
                Truncate(state),
                start);
        }

        private static string ResolveDetails(SessionSnapshot snapshot, PresenceText text)
        {
            switch (snapshot.GameMode)
            {
                case SessionGameMode.Startup:
                    return text.Starting;
                case SessionGameMode.MainMenu:
                    return text.MainMenu;
                case SessionGameMode.Quit:
                    return text.Quitting;
                case SessionGameMode.UpSell:
                    return text.ExtraContent;
                case SessionGameMode.CreditsScroll:
                    return text.Credits;
                case SessionGameMode.WorldMap:
                    return text.WorldMap;
                case SessionGameMode.Menu:
                    return text.Menu;
                case SessionGameMode.Game:
                    if (snapshot.IsInventoryOpen)
                        return text.Inventory;
                    if (snapshot.IsInDialogue)
                        return text.Dialogue;
                    if (snapshot.IsInMenu)
                        return text.Menu;
                    if (snapshot.IsPaused)
                        return text.Paused;
                    return text.Playing;
                default:
                    return text.Playing;
            }
        }

        private static string BuildState(
            SessionSnapshot snapshot,
            PresenceText text,
            PresenceOptions options)
        {
            var parts = new List<string>();

            var hasWorld = HasWorld(snapshot);
            var region = hasWorld ? snapshot.RegionDisplayName : null;
            if (hasWorld && string.IsNullOrWhiteSpace(region))
                region = text.UnknownRegion;

            if (options.ShowRegion && !string.IsNullOrWhiteSpace(region))
                parts.Add(region!);

            if (options.ShowLevel && snapshot.Level is int level && level > 0)
                parts.Add(text.Level(level));

            if (options.ShowProgress
                && snapshot.CompletionPercentage is double progress
                && progress > 0)
            {
                parts.Add(text.Progress(progress));
            }

            if (options.ShowGold && snapshot.Gold is int gold && gold > 0)
                parts.Add(text.Gold(gold));

            if (options.ShowQuests && snapshot.ActiveQuestCount is int quests && quests > 0)
                parts.Add(text.Quests(quests));

            return string.Join(" • ", parts);
        }

        private static bool HasWorld(SessionSnapshot snapshot) =>
            snapshot.GameMode is SessionGameMode.Game
                or SessionGameMode.Menu
                or SessionGameMode.WorldMap;

        private static DateTimeOffset? ResolveStart(SessionSnapshot snapshot, DateTimeOffset now)
        {
            if (!snapshot.SessionDuration.HasValue || snapshot.SessionDuration.Value <= TimeSpan.Zero)
                return null;

            if (snapshot.GameMode is SessionGameMode.Startup
                or SessionGameMode.MainMenu
                or SessionGameMode.Quit)
            {
                return null;
            }

            return now - snapshot.SessionDuration.Value;
        }

        private static string Truncate(string value) =>
            value.Length <= MaxFieldLength ? value : value.Substring(0, MaxFieldLength);
    }
}
