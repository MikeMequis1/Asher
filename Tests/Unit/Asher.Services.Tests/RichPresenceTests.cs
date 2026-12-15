using Asher.Patching.RichPresence;
using Asher.SDK.Session;

namespace Asher.Services.Tests;

public sealed class RichPresenceComposerTests
{
    private static SessionSnapshot Snapshot(
        SessionGameMode mode,
        bool inventory = false,
        bool dialogue = false,
        bool menu = false,
        bool paused = false,
        string? region = "The Glade",
        int? level = 24,
        TimeSpan? session = null,
        double? completion = null,
        int? gold = null,
        int? quests = null)
    {
        return new SessionSnapshot.Builder
        {
            IsAvailable = true,
            GameMode = mode,
            IsInventoryOpen = inventory,
            IsInDialogue = dialogue,
            IsInMenu = menu,
            IsPaused = paused,
            RegionName = region,
            RegionDisplayName = region,
            Level = level,
            SessionDuration = session,
            CompletionPercentage = completion,
            Gold = gold,
            ActiveQuestCount = quests
        }.Build();
    }

    [Theory]
    [InlineData(SessionGameMode.Startup, "Starting Dust")]
    [InlineData(SessionGameMode.MainMenu, "In the main menu")]
    [InlineData(SessionGameMode.Menu, "In a menu")]
    [InlineData(SessionGameMode.WorldMap, "Viewing the world map")]
    [InlineData(SessionGameMode.Quit, "Closing Dust")]
    [InlineData(SessionGameMode.UpSell, "Viewing extra content")]
    [InlineData(SessionGameMode.CreditsScroll, "Watching credits")]
    public void MapsPrimaryModes(SessionGameMode mode, string expected)
    {
        var activity = new PresenceComposer().Compose(
            Snapshot(mode, session: mode == SessionGameMode.MainMenu ? null : TimeSpan.FromSeconds(10)),
            "en-US",
            DateTimeOffset.UnixEpoch.AddSeconds(100));

        Assert.NotNull(activity);
        Assert.Equal(expected, activity!.Details);
    }

    [Fact]
    public void InventoryDialogueMenuAndPauseAreSecondaryStates()
    {
        var now = DateTimeOffset.UnixEpoch.AddSeconds(100);
        var composer = new PresenceComposer();

        Assert.Equal("Managing inventory", composer.Compose(Snapshot(SessionGameMode.Game, inventory: true), "en-US", now)!.Details);
        Assert.Equal("In conversation", composer.Compose(Snapshot(SessionGameMode.Game, dialogue: true), "en-US", now)!.Details);
        Assert.Equal("In a menu", composer.Compose(Snapshot(SessionGameMode.Game, menu: true), "en-US", now)!.Details);
        Assert.Equal("Paused", composer.Compose(Snapshot(SessionGameMode.Game, paused: true), "en-US", now)!.Details);
    }

    [Fact]
    public void GameplayUsesRegionAndLevel()
    {
        var now = DateTimeOffset.UnixEpoch.AddSeconds(100);
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.Game, region: "Abadis Forest", level: 24, session: TimeSpan.FromSeconds(30)),
            "en-US",
            now);

        Assert.NotNull(activity);
        Assert.Equal("Exploring", activity!.Details);
        Assert.Equal("Abadis Forest • Level 24", activity.State);
        Assert.Equal(now.AddSeconds(-30), activity.StartTimestamp);
    }

    [Fact]
    public void StandardPresetShowsRegionAndLevelOnly()
    {
        var now = DateTimeOffset.UnixEpoch.AddSeconds(100);
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.Game, region: "Abadis Forest", level: 24, session: TimeSpan.FromSeconds(30)),
            "en-US",
            now,
            now.AddSeconds(-30),
            PresenceOptions.Standard);

        Assert.NotNull(activity);
        Assert.Equal("Abadis Forest • Level 24", activity!.State);
        Assert.Equal(now.AddSeconds(-30), activity.StartTimestamp);
    }

    [Fact]
    public void MinimalPresetHidesTheSecondLine()
    {
        var now = DateTimeOffset.UnixEpoch.AddSeconds(100);
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.Game, session: TimeSpan.FromSeconds(30)),
            "en-US",
            now,
            now.AddSeconds(-30),
            PresenceOptions.Minimal);

        Assert.NotNull(activity);
        Assert.Equal("Exploring", activity!.Details);
        Assert.Equal(string.Empty, activity.State);
    }

    [Fact]
    public void DetailedPresetShowsProgressAndGold()
    {
        var now = DateTimeOffset.UnixEpoch.AddSeconds(100);
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.Game, completion: 62.5, gold: 2318),
            "pt-BR",
            now,
            now.AddSeconds(-30),
            PresenceOptions.Detailed);

        Assert.NotNull(activity);
        Assert.Equal("The Glade • Nível 24 • 62,5% • 2.318 ouro", activity!.State);
    }

    [Fact]
    public void CustomOptionsRespectEachFlag()
    {
        var now = DateTimeOffset.UnixEpoch.AddSeconds(100);
        var options = new PresenceOptions(
            showRegion: false,
            showLevel: true,
            showProgress: false,
            showGold: true,
            showQuests: true,
            showTimer: false);

        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.Game, completion: 62.5, gold: 2318, quests: 6),
            "en-US",
            now,
            now.AddSeconds(-30),
            options);

        Assert.NotNull(activity);
        Assert.Equal("Level 24 • 2,318 gold • 6 quests", activity!.State);
        Assert.Null(activity.StartTimestamp);
    }

    [Fact]
    public void MissingAndZeroOptionalValuesAreOmitted()
    {
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.MainMenu, region: null, level: 0, completion: 0, gold: 0, quests: 0),
            "en-US",
            DateTimeOffset.UnixEpoch,
            null,
            PresenceOptions.Detailed);

        Assert.NotNull(activity);
        Assert.Equal(string.Empty, activity!.State);
    }

    [Fact]
    public void MissingRegionAndZeroLevelAreNotInvented()
    {
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.MainMenu, region: null, level: 0),
            "en-US",
            DateTimeOffset.UnixEpoch);

        Assert.NotNull(activity);
        Assert.Equal("In the main menu", activity!.Details);
        Assert.Equal(string.Empty, activity.State);
        Assert.Null(activity.StartTimestamp);
    }

    [Fact]
    public void MainMenuDoesNotShowARegion()
    {
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.MainMenu, region: "glade", level: 0),
            "en-US",
            DateTimeOffset.UnixEpoch,
            null,
            PresenceOptions.Standard);

        Assert.NotNull(activity);
        Assert.Equal(string.Empty, activity!.State);
    }

    [Fact]
    public void GameplayWithoutDisplayNameUsesLocalizedFallback()
    {
        var snapshot = new SessionSnapshot.Builder
        {
            IsAvailable = true,
            GameMode = SessionGameMode.Game,
            RegionName = "glade",
            RegionDisplayName = null,
            Level = 0
        }.Build();

        var activity = new PresenceComposer().Compose(
            snapshot,
            "pt-BR",
            DateTimeOffset.UnixEpoch,
            null,
            PresenceOptions.Standard);

        Assert.NotNull(activity);
        Assert.Equal("Mundo de Dust", activity!.State);
    }

    [Fact]
    public void LocalizesDetailsAndLevel()
    {
        var now = DateTimeOffset.UnixEpoch;
        var composer = new PresenceComposer();
        var game = Snapshot(SessionGameMode.Game, region: "The Glade", level: 24);

        Assert.Equal("Explorando", composer.Compose(game, "pt-BR", now)!.Details);
        Assert.Equal("The Glade • Nível 24", composer.Compose(game, "pt-BR", now)!.State);
        Assert.Equal("Explorando", composer.Compose(game, "es-ES", now)!.Details);
        Assert.Equal("The Glade • Nivel 24", composer.Compose(game, "es-ES", now)!.State);
    }

    [Fact]
    public void KeyIgnoresTimestampAndChangesWithContent()
    {
        var first = new PresenceActivity("Exploring", "The Glade", DateTimeOffset.UnixEpoch);
        var later = new PresenceActivity("Exploring", "The Glade", DateTimeOffset.UnixEpoch.AddSeconds(5));
        var other = new PresenceActivity("Exploring", "Aurora Village", DateTimeOffset.UnixEpoch);

        Assert.Equal(first.Key, later.Key);
        Assert.NotEqual(first.Key, other.Key);
    }

    [Fact]
    public void UnavailableSnapshotHasNoActivity()
    {
        Assert.Null(new PresenceComposer().Compose(null, "en-US", DateTimeOffset.UnixEpoch));
        Assert.Null(new PresenceComposer().Compose(SessionSnapshot.Unavailable, "en-US", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void LongFieldsAreTruncated()
    {
        var region = new string('R', 200);
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.Game, region: region, level: 1),
            "en-US",
            DateTimeOffset.UnixEpoch);

        Assert.NotNull(activity);
        Assert.True(activity!.State.Length <= 128);
    }
}

public sealed class PresenceServiceTests
{
    private sealed class FakeTransport : IPresenceTransport
    {
        public bool Connected { get; private set; }
        public int ConnectCalls { get; private set; }
        public int DisconnectCalls { get; private set; }
        public int SendCalls { get; private set; }
        public bool ConnectResult { get; set; } = true;
        public PresenceSendResult SendResult { get; set; } = PresenceSendResult.Sent();
        public PresenceActivity? LastActivity { get; private set; }

        public bool IsConnected => Connected;

        public bool Connect()
        {
            ConnectCalls++;
            Connected = ConnectResult;
            return ConnectResult;
        }

        public void Disconnect()
        {
            DisconnectCalls++;
            Connected = false;
        }

        public PresenceSendResult Send(PresenceActivity activity)
        {
            SendCalls++;
            LastActivity = activity;
            return SendResult;
        }
    }

    private sealed class Clock
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch.AddSeconds(100);
    }

    private static SessionSnapshot Game(string region = "The Glade", int level = 24) =>
        new SessionSnapshot.Builder
        {
            IsAvailable = true,
            GameMode = SessionGameMode.Game,
            RegionName = region,
            RegionDisplayName = region,
            Level = level,
            SessionDuration = TimeSpan.FromSeconds(10)
        }.Build();

    private static PresenceService Create(
        FakeTransport transport,
        Clock clock,
        Func<SessionSnapshot?> snapshot,
        bool enabled = true,
        TimeSpan? interval = null,
        PresenceOptions? options = null)
    {
        return new PresenceService(
            snapshot,
            transport,
            new PresenceComposer(),
            "en-US",
            interval ?? TimeSpan.FromSeconds(1),
            clock: () => clock.Now,
            enabled: enabled,
            options: options);
    }

    [Fact]
    public void SendsOnceAndDeduplicatesIdenticalPresence()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var service = Create(transport, clock, () => Game());

        Assert.True(service.Poll());
        Assert.Equal(1, transport.SendCalls);
        Assert.False(service.Poll());
        Assert.Equal(1, transport.SendCalls);
    }

    [Fact]
    public void SendsChangedPresenceAfterThrottle()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var state = Game();
        var service = Create(transport, clock, () => state);

        Assert.True(service.Poll());
        state = Game("Aurora Village", 24);
        clock.Now = clock.Now.AddMilliseconds(500);
        Assert.False(service.Poll());
        clock.Now = clock.Now.AddSeconds(1);
        Assert.True(service.Poll());
        Assert.Equal(2, transport.SendCalls);
        Assert.Contains("Aurora Village", transport.LastActivity!.State);
    }

    [Fact]
    public void RetriesConnectionAndSendAfterFailure()
    {
        var transport = new FakeTransport { ConnectResult = false };
        var clock = new Clock();
        var state = Game();
        var service = Create(transport, clock, () => state);

        Assert.False(service.Poll());
        Assert.Equal(1, transport.ConnectCalls);

        transport.ConnectResult = true;
        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(service.Poll());
        Assert.Equal(1, transport.SendCalls);

        transport.SendResult = PresenceSendResult.TransportFailure("simulated");
        state = Game("Aurora Village");
        clock.Now = clock.Now.AddSeconds(2);
        Assert.False(service.Poll());
        Assert.False(transport.Connected);

        transport.SendResult = PresenceSendResult.Sent();
        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(service.Poll());
        Assert.True(transport.Connected);
        Assert.Equal(3, transport.SendCalls);
    }

    [Fact]
    public void RejectedSendIsNotMarkedAsSentAndRetries()
    {
        var transport = new FakeTransport
        {
            SendResult = PresenceSendResult.Rejected("invalid activity")
        };
        var clock = new Clock();
        var service = Create(transport, clock, () => Game());

        Assert.False(service.Poll());
        Assert.Equal(1, transport.SendCalls);
        Assert.True(transport.Connected);

        transport.SendResult = PresenceSendResult.Sent();
        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(service.Poll());
        Assert.Equal(2, transport.SendCalls);
    }

    [Fact]
    public void RejectedSendDoesNotDisconnect()
    {
        var transport = new FakeTransport
        {
            SendResult = PresenceSendResult.Rejected("invalid activity")
        };
        var clock = new Clock();
        var service = Create(transport, clock, () => Game());

        Assert.False(service.Poll());
        Assert.Equal(0, transport.DisconnectCalls);
        Assert.True(transport.Connected);
    }

    [Fact]
    public void ReusesTheSessionStartAcrossStatusChanges()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var state = Game();
        var service = Create(transport, clock, () => state);

        Assert.True(service.Poll());
        var firstStart = transport.LastActivity!.StartTimestamp;
        Assert.NotNull(firstStart);

        state = Game("Aurora Village");
        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(service.Poll());

        Assert.Equal(firstStart, transport.LastActivity!.StartTimestamp);
    }

    [Fact]
    public void KeepsTheSessionStartAcrossStatusChangesAndTheMainMenu()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var state = Game();
        var service = Create(transport, clock, () => state);
        Assert.True(service.Poll());
        var firstStart = transport.LastActivity!.StartTimestamp;
        Assert.NotNull(firstStart);

        state = Game("Aurora Village");
        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(service.Poll());
        Assert.Equal(firstStart, transport.LastActivity!.StartTimestamp);

        state = new SessionSnapshot.Builder
        {
            IsAvailable = true,
            GameMode = SessionGameMode.MainMenu
        }.Build();
        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(service.Poll());
        Assert.Equal(firstStart, transport.LastActivity!.StartTimestamp);

        state = Game();
        clock.Now = clock.Now.AddSeconds(20);
        Assert.True(service.Poll());
        Assert.Equal(firstStart, transport.LastActivity!.StartTimestamp);
    }

    [Fact]
    public void SessionDurationSeedsTheInitialStart()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var state = new SessionSnapshot.Builder
        {
            IsAvailable = true,
            GameMode = SessionGameMode.Game,
            SessionDuration = TimeSpan.FromSeconds(30)
        }.Build();
        var service = Create(transport, clock, () => state);

        Assert.True(service.Poll());
        Assert.Equal(clock.Now.AddSeconds(-30), transport.LastActivity!.StartTimestamp);
    }

    [Fact]
    public void FrozenStartSurvivesTheMainMenuAndANewGameSession()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var state = new SessionSnapshot.Builder
        {
            IsAvailable = true,
            GameMode = SessionGameMode.Game,
            SessionDuration = TimeSpan.FromSeconds(30)
        }.Build();
        var service = Create(transport, clock, () => state);
        Assert.True(service.Poll());
        var firstStart = transport.LastActivity!.StartTimestamp;

        state = new SessionSnapshot.Builder
        {
            IsAvailable = true,
            GameMode = SessionGameMode.MainMenu
        }.Build();
        clock.Now = clock.Now.AddSeconds(5);
        Assert.True(service.Poll());
        Assert.Equal(firstStart, transport.LastActivity!.StartTimestamp);

        state = new SessionSnapshot.Builder
        {
            IsAvailable = true,
            GameMode = SessionGameMode.Game,
            SessionDuration = TimeSpan.Zero
        }.Build();
        clock.Now = clock.Now.AddSeconds(5);
        Assert.True(service.Poll());
        Assert.Equal(firstStart, transport.LastActivity!.StartTimestamp);
    }

    [Fact]
    public void UpdateConfigAppliesNewOptionsAndLanguage()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var service = Create(transport, clock, () => Game());
        Assert.True(service.Poll());
        Assert.Equal("Exploring", transport.LastActivity!.Details);
        Assert.Equal("The Glade • Level 24", transport.LastActivity!.State);

        service.UpdateConfig(true, "pt-BR", PresenceOptions.Minimal);
        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(service.Poll());
        Assert.Equal("Explorando", transport.LastActivity!.Details);
        Assert.Equal(string.Empty, transport.LastActivity!.State);
    }

    [Fact]
    public void TurningTheTimerOffSendsAnUpdate()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var service = Create(transport, clock, () => Game());
        Assert.True(service.Poll());
        Assert.NotNull(transport.LastActivity!.StartTimestamp);

        service.UpdateConfig(true, "en-US", new PresenceOptions(showTimer: false));
        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(service.Poll());

        Assert.Null(transport.LastActivity!.StartTimestamp);
        Assert.Equal(2, transport.SendCalls);
    }

    [Fact]
    public void DisabledServiceDoesNotConnectOrSend()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var service = Create(transport, clock, () => Game(), enabled: false);

        Assert.False(service.Poll());
        Assert.Equal(0, transport.ConnectCalls);
        Assert.Equal(0, transport.SendCalls);
    }

    [Fact]
    public void DisabledServiceCanBeEnabledDynamically()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var service = Create(transport, clock, () => Game(), enabled: false);

        Assert.False(service.Poll());
        Assert.Equal(0, transport.ConnectCalls);

        service.UpdateConfig(true, "en-US", PresenceOptions.Standard);
        clock.Now = clock.Now.AddSeconds(1);

        Assert.True(service.Poll());
        Assert.Equal(1, transport.ConnectCalls);
        Assert.Equal(1, transport.SendCalls);
    }

    [Fact]
    public void StopDisconnectsAndClearsState()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var service = Create(transport, clock, () => Game());
        Assert.True(service.Poll());
        Assert.True(transport.Connected);

        service.Stop();

        Assert.False(transport.Connected);
        Assert.True(transport.DisconnectCalls >= 1);
        Assert.False(service.Poll());
    }
}
