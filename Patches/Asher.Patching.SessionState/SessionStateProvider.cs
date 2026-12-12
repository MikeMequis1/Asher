using Asher.SDK.Session;
using System;
using System.Threading;

namespace Asher.Patching.SessionState
{
    /// <summary>
    /// Coordinates sampling, session timing and publication of immutable snapshots.
    /// Game reads happen on the game thread through the Update postfix.
    /// </summary>
    internal sealed class SessionStateProvider : ISessionStateSource
    {
        private static readonly TimeSpan DefaultSampleInterval = TimeSpan.FromMilliseconds(250);

        private readonly ISessionStateReader _reader;
        private readonly ISessionClock _clock;
        private readonly TimeSpan _sampleInterval;

        private readonly object _lifecycleSync = new object();
        private SessionSnapshot? _snapshot;
        private TimeSpan? _lastSampleAt;
        private TimeSpan? _sessionStartedAt;
        private TimeSpan _gameplayDuration;
        private bool _running;
        private bool _lastWasGameplay;

        public SessionStateProvider(
            ISessionStateReader reader,
            ISessionClock clock,
            TimeSpan? sampleInterval = null)
        {
            _reader = reader;
            _clock = clock;
            _sampleInterval = sampleInterval ?? DefaultSampleInterval;
        }

        public void Start()
        {
            lock (_lifecycleSync)
            {
                Volatile.Write(ref _running, true);
                Volatile.Write(ref _snapshot, null);
                _lastSampleAt = null;
                _sessionStartedAt = null;
                _gameplayDuration = TimeSpan.Zero;
                _lastWasGameplay = false;
            }
        }

        public void Stop()
        {
            lock (_lifecycleSync)
            {
                Volatile.Write(ref _running, false);
                Volatile.Write(ref _snapshot, null);
                _lastSampleAt = null;
                _sessionStartedAt = null;
                _gameplayDuration = TimeSpan.Zero;
                _lastWasGameplay = false;
            }
        }

        /// <summary>Called once per game Update; throttled to the sample interval.</summary>
        public void Update()
        {
            if (!Volatile.Read(ref _running))
                return;

            var now = _clock.Elapsed;
            if (_lastSampleAt.HasValue && now - _lastSampleAt.Value < _sampleInterval)
                return;

            var elapsedSinceLast = _lastSampleAt.HasValue
                ? now - _lastSampleAt.Value
                : TimeSpan.Zero;
            _lastSampleAt = now;

            SessionRawState? raw;
            try
            {
                raw = _reader.Read();
            }
            catch
            {
                raw = null;
            }

            if (raw == null || !raw.GameMode.HasValue)
            {
                Volatile.Write(ref _snapshot, SessionSnapshot.Unavailable);
                _lastWasGameplay = false;
                return;
            }

            var mode = SessionModeMapper.Map(raw.GameMode);
            var isGameplay = ComputeGameplay(raw, mode);
            var isMenu = ComputeMenu(raw, mode);
            var isInventoryOpen = raw.InventoryState.HasValue && raw.InventoryState.Value != 0;
            var isDialogue = raw.DialogueState.HasValue && raw.DialogueState.Value == 2;

            if (_lastWasGameplay && _sessionStartedAt.HasValue)
                _gameplayDuration += elapsedSinceLast;

            if (mode == SessionGameMode.Game)
            {
                if (!_sessionStartedAt.HasValue)
                {
                    _sessionStartedAt = now;
                    _gameplayDuration = TimeSpan.Zero;
                }
            }
            else if (mode is SessionGameMode.MainMenu
                     or SessionGameMode.Startup
                     or SessionGameMode.CreditsScroll
                     or SessionGameMode.Quit)
            {
                _sessionStartedAt = null;
                _gameplayDuration = TimeSpan.Zero;
            }

            _lastWasGameplay = isGameplay;

            var snapshot = BuildSnapshot(
                raw,
                mode,
                isGameplay,
                isMenu,
                isInventoryOpen,
                isDialogue,
                now);
            Volatile.Write(ref _snapshot, snapshot);
        }

        public bool TryGetSnapshot(out SessionSnapshot snapshot)
        {
            var current = Volatile.Read(ref _snapshot);
            if (current != null && current.IsAvailable)
            {
                snapshot = current;
                return true;
            }

            snapshot = SessionSnapshot.Unavailable;
            return false;
        }

        private SessionSnapshot BuildSnapshot(
            SessionRawState raw,
            SessionGameMode mode,
            bool isGameplay,
            bool isMenu,
            bool isInventoryOpen,
            bool isDialogue,
            TimeSpan now)
        {
            var builder = new SessionSnapshot.Builder
            {
                IsAvailable = true,
                GameMode = mode,
                IsInGameplay = isGameplay,
                IsPaused = raw.IsPaused == true,
                IsInMenu = isMenu,
                IsInventoryOpen = isInventoryOpen,
                IsInDialogue = isDialogue,
                RegionName = NullIfEmpty(raw.RegionName),
                RegionDisplayName = NullIfEmpty(raw.RegionDisplayName),
                MapPath = NullIfEmpty(raw.MapPath),
                CurrentHealth = raw.CurrentHealth,
                MaximumHealth = raw.MaximumHealth,
                Level = raw.Level,
                Experience = raw.Experience,
                ExperienceToNextLevel = raw.ExperienceToNextLevel,
                SkillPoints = raw.SkillPoints,
                Gold = raw.Gold,
                CompletionPercentage = FiniteOrNull(raw.Completion),
                PlayerLifeState = raw.PlayerLifeState,
                CurrentEvent = raw.CurrentEvent,
                CurrentSideEvent = raw.CurrentSideEvent,
                HasActiveEvent = raw.HasActiveEvent,
                ActiveQuestCount = raw.ActiveQuestCount,
                CompletedQuestCount = raw.CompletedQuestCount
            };

            if (raw.CurrentHealth.HasValue && raw.MaximumHealth.HasValue && raw.MaximumHealth.Value > 0)
            {
                builder.HealthPercentage =
                    100.0 * raw.CurrentHealth.Value / raw.MaximumHealth.Value;
            }
            else if (raw.LifeBarPercent.HasValue && !float.IsNaN(raw.LifeBarPercent.Value)
                     && !float.IsInfinity(raw.LifeBarPercent.Value))
            {
                builder.HealthPercentage = raw.LifeBarPercent.Value * 100.0;
            }

            if (raw.SavePlayTimeSeconds.HasValue
                && !double.IsNaN(raw.SavePlayTimeSeconds.Value)
                && !double.IsInfinity(raw.SavePlayTimeSeconds.Value)
                && raw.SavePlayTimeSeconds.Value >= 0)
            {
                builder.SavePlayTime = TimeSpan.FromSeconds(raw.SavePlayTimeSeconds.Value);
            }

            if (_sessionStartedAt.HasValue)
            {
                builder.SessionDuration = now - _sessionStartedAt.Value;
                builder.GameplayDuration = _gameplayDuration;
            }

            return builder.Build();
        }

        private static bool ComputeGameplay(SessionRawState raw, SessionGameMode mode) =>
            mode == SessionGameMode.Game
            && raw.IsPaused != true
            && (!raw.InventoryState.HasValue || raw.InventoryState.Value == 0)
            && (!raw.MenuMode.HasValue || raw.MenuMode.Value == 0)
            && (!raw.DialogueState.HasValue || raw.DialogueState.Value == 0)
            && (!raw.PlayerLifeState.HasValue || raw.PlayerLifeState.Value == 0);

        private static bool ComputeMenu(SessionRawState raw, SessionGameMode mode) =>
            mode is SessionGameMode.MainMenu
                or SessionGameMode.Menu
                or SessionGameMode.UpSell
                or SessionGameMode.CreditsScroll
            || (raw.MenuMode.HasValue && raw.MenuMode.Value != 0);

        private static string? NullIfEmpty(string? value) =>
            string.IsNullOrEmpty(value) ? null : value;

        private static double? FiniteOrNull(float? value)
        {
            if (!value.HasValue || float.IsNaN(value.Value) || float.IsInfinity(value.Value))
                return null;

            return value.Value;
        }
    }
}
