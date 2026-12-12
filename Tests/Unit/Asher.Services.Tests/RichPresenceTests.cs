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
    public void Maps_primary_modes(SessionGameMode mode, string expected)
    {
        var activity = new PresenceComposer().Compose(
            Snapshot(mode, session: mode == SessionGameMode.MainMenu ? null : TimeSpan.FromSeconds(10)),
            "en-US",
            DateTimeOffset.UnixEpoch.AddSeconds(100));

        Assert.NotNull(activity);
        Assert.Equal(expected, activity!.Details);
    }

    [Fact]
    public void Inventory_dialogue_menu_and_pause_are_secondary_states()
    {
        var now = DateTimeOffset.UnixEpoch.AddSeconds(100);
        var composer = new PresenceComposer();

        Assert.Equal("Managing inventory", composer.Compose(Snapshot(SessionGameMode.Game, inventory: true), "en-US", now)!.Details);
        Assert.Equal("In conversation", composer.Compose(Snapshot(SessionGameMode.Game, dialogue: true), "en-US", now)!.Details);
        Assert.Equal("In a menu", composer.Compose(Snapshot(SessionGameMode.Game, menu: true), "en-US", now)!.Details);
        Assert.Equal("Paused", composer.Compose(Snapshot(SessionGameMode.Game, paused: true), "en-US", now)!.Details);
    }

    [Fact]
    public void Gameplay_uses_region_and_level()
    {
        var now = DateTimeOffset.UnixEpoch.AddSeconds(100);
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.Game, region: "Abadis Forest", level: 24, session: TimeSpan.FromSeconds(30)),
            "en-US",
            now);

        Assert.NotNull(activity);
        Assert.Equal("Exploring Dust", activity!.Details);
        Assert.Equal("Abadis Forest • Level 24", activity.State);
        Assert.Equal(now.AddSeconds(-30), activity.StartTimestamp);
    }

    [Fact]
    public void Standard_preset_shows_region_and_level_only()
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
    public void Minimal_preset_hides_the_second_line()
    {
        var now = DateTimeOffset.UnixEpoch.AddSeconds(100);
        var activity = new PresenceComposer().Compose(
            Snapshot(SessionGameMode.Game, session: TimeSpan.FromSeconds(30)),
            "en-US",
            now,
            now.AddSeconds(-30),
            PresenceOptions.Minimal);

        Assert.NotNull(activity);
        Assert.Equal("Exploring Dust", activity!.Details);
        Assert.Equal(string.Empty, activity.State);
    }

    [Fact]
    public void Detailed_preset_shows_progress_and_gold()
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
    public void Custom_options_respect_each_flag()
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
    public void Missing_and_zero_optional_values_are_omitted()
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
    public void Missing_region_and_zero_level_are_not_invented()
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
    public void Main_menu_does_not_show_a_region()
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
    public void Gameplay_without_display_name_uses_localized_fallback()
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
    public void Localizes_details_and_level()
    {
        var now = DateTimeOffset.UnixEpoch;
        var composer = new PresenceComposer();
        var game = Snapshot(SessionGameMode.Game, region: "The Glade", level: 24);

        Assert.Equal("Explorando Dust", composer.Compose(game, "pt-BR", now)!.Details);
        Assert.Equal("The Glade • Nível 24", composer.Compose(game, "pt-BR", now)!.State);
        Assert.Equal("Explorando Dust", composer.Compose(game, "es-ES", now)!.Details);
        Assert.Equal("The Glade • Nivel 24", composer.Compose(game, "es-ES", now)!.State);
    }

    [Fact]
    public void Key_ignores_timestamp_and_changes_with_content()
    {
        var first = new PresenceActivity("Exploring Dust", "The Glade", DateTimeOffset.UnixEpoch);
        var later = new PresenceActivity("Exploring Dust", "The Glade", DateTimeOffset.UnixEpoch.AddSeconds(5));
        var other = new PresenceActivity("Exploring Dust", "Aurora Village", DateTimeOffset.UnixEpoch);

        Assert.Equal(first.Key, later.Key);
        Assert.NotEqual(first.Key, other.Key);
    }

    [Fact]
    public void Unavailable_snapshot_has_no_activity()
    {
        Assert.Null(new PresenceComposer().Compose(null, "en-US", DateTimeOffset.UnixEpoch));
        Assert.Null(new PresenceComposer().Compose(SessionSnapshot.Unavailable, "en-US", DateTimeOffset.UnixEpoch));
    }

    [Fact]
    public void Long_fields_are_truncated()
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
    public void Sends_once_and_deduplicates_identical_presence()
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
    public void Sends_changed_presence_after_throttle()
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
    public void Retries_connection_and_send_after_failure()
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
    public void Rejected_send_is_not_marked_as_sent_and_retries()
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
    public void Rejected_send_does_not_disconnect()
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
    public void Reuses_the_session_start_across_status_changes()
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
    public void Keeps_the_session_start_across_status_changes_and_the_main_menu()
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
    public void Session_duration_seeds_the_initial_start()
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
    public void Frozen_start_survives_the_main_menu_and_a_new_game_session()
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
    public void UpdateConfig_applies_new_options_and_language()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var service = Create(transport, clock, () => Game());
        Assert.True(service.Poll());
        Assert.Equal("Exploring Dust", transport.LastActivity!.Details);
        Assert.Equal("The Glade • Level 24", transport.LastActivity!.State);

        service.UpdateConfig(true, "pt-BR", PresenceOptions.Minimal);
        clock.Now = clock.Now.AddSeconds(2);
        Assert.True(service.Poll());
        Assert.Equal("Explorando Dust", transport.LastActivity!.Details);
        Assert.Equal(string.Empty, transport.LastActivity!.State);
    }

    [Fact]
    public void Turning_the_timer_off_sends_an_update()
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
    public void Disabled_service_does_not_connect_or_send()
    {
        var transport = new FakeTransport();
        var clock = new Clock();
        var service = Create(transport, clock, () => Game(), enabled: false);

        Assert.False(service.Poll());
        Assert.Equal(0, transport.ConnectCalls);
        Assert.Equal(0, transport.SendCalls);
    }

    [Fact]
    public void Disabled_service_can_be_enabled_dynamically()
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
    public void Stop_disconnects_and_clears_state()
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
