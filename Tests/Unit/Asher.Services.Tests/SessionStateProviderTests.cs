using Asher.Patching.SessionState;
using Asher.SDK.Session;

namespace Asher.Services.Tests;

public class SessionModeMapperTests
{
    [Theory]
    [InlineData(0, SessionGameMode.MainMenu)]
    [InlineData(1, SessionGameMode.Game)]
    [InlineData(2, SessionGameMode.Menu)]
    [InlineData(3, SessionGameMode.WorldMap)]
    [InlineData(4, SessionGameMode.Quit)]
    [InlineData(5, SessionGameMode.UpSell)]
    [InlineData(6, SessionGameMode.Startup)]
    [InlineData(7, SessionGameMode.CreditsScroll)]
    [InlineData(8, SessionGameMode.Unknown)]
    [InlineData(-1, SessionGameMode.Unknown)]
    public void Maps_known_and_unknown_modes(int value, SessionGameMode expected)
    {
        Assert.Equal(expected, SessionModeMapper.Map(value));
        Assert.Equal(SessionGameMode.Unknown, SessionModeMapper.Map(null));
    }
}

public class SessionStateProviderTests
{
    private sealed class FakeClock : ISessionClock
    {
        public TimeSpan Elapsed { get; set; }
    }

    private sealed class FakeReader : ISessionStateReader
    {
        public SessionRawState? State { get; set; }
        public int Reads { get; private set; }

        public SessionRawState? Read()
        {
            Reads++;
            return State;
        }
    }

    private static SessionRawState GameState(int mode = 1) => new()
    {
        GameMode = mode,
        MapPath = "forest01",
        RegionName = "forest",
        RegionDisplayName = "Denham",
        CurrentHealth = 40,
        MaximumHealth = 80,
        Level = 12,
        Experience = 500,
        ExperienceToNextLevel = 900,
        SkillPoints = 2,
        Gold = 123,
        Completion = 42.5f,
        SavePlayTimeSeconds = 3600,
        IsPaused = false,
        InventoryState = 0,
        MenuMode = 0,
        DialogueState = 0,
        PlayerLifeState = 0,
        CurrentEvent = 50,
        CurrentSideEvent = -1,
        HasActiveEvent = false,
        ActiveQuestCount = 3,
        CompletedQuestCount = 4
    };

    [Fact]
    public void Full_snapshot_preserves_unknown_and_known_values()
    {
        var clock = new FakeClock();
        var reader = new FakeReader { State = GameState() };
        var provider = new SessionStateProvider(reader, clock, TimeSpan.Zero);
        provider.Start();
        provider.Update();
        clock.Elapsed = TimeSpan.FromSeconds(10);
        provider.Update();

        Assert.True(provider.TryGetSnapshot(out var snapshot));
        Assert.True(snapshot.IsAvailable);
        Assert.Equal(SessionGameMode.Game, snapshot.GameMode);
        Assert.True(snapshot.IsInGameplay);
        Assert.Equal("forest01", snapshot.MapPath);
        Assert.Equal("forest", snapshot.RegionName);
        Assert.Equal("Denham", snapshot.RegionDisplayName);
        Assert.Equal(40, snapshot.CurrentHealth);
        Assert.Equal(80, snapshot.MaximumHealth);
        Assert.Equal(50.0, snapshot.HealthPercentage);
        Assert.Equal(12, snapshot.Level);
        Assert.Equal(500, snapshot.Experience);
        Assert.Equal(900, snapshot.ExperienceToNextLevel);
        Assert.Equal(2, snapshot.SkillPoints);
        Assert.Equal(123, snapshot.Gold);
        Assert.Equal(42.5, snapshot.CompletionPercentage);
        Assert.Equal(TimeSpan.FromSeconds(10), snapshot.SessionDuration);
        Assert.Equal(TimeSpan.FromSeconds(10), snapshot.GameplayDuration);
        Assert.Equal(TimeSpan.FromHours(1), snapshot.SavePlayTime);
    }

    [Fact]
    public void Missing_optional_objects_produce_nulls_not_zeroes()
    {
        var provider = new SessionStateProvider(
            new FakeReader { State = new SessionRawState { GameMode = 1 } },
            new FakeClock(),
            TimeSpan.Zero);
        provider.Start();
        provider.Update();

        Assert.True(provider.TryGetSnapshot(out var snapshot));
        Assert.Null(snapshot.CurrentHealth);
        Assert.Null(snapshot.MaximumHealth);
        Assert.Null(snapshot.HealthPercentage);
        Assert.Null(snapshot.Level);
        Assert.Null(snapshot.Gold);
        Assert.Null(snapshot.RegionName);
        Assert.Null(snapshot.SavePlayTime);
        Assert.Null(snapshot.ActiveQuestCount);
        Assert.True(snapshot.IsInGameplay);
    }

    [Fact]
    public void Startup_is_available_without_location_or_session()
    {
        var provider = new SessionStateProvider(
            new FakeReader { State = new SessionRawState { GameMode = 6 } },
            new FakeClock(),
            TimeSpan.Zero);
        provider.Start();
        provider.Update();

        Assert.True(provider.TryGetSnapshot(out var snapshot));
        Assert.True(snapshot.IsAvailable);
        Assert.Equal(SessionGameMode.Startup, snapshot.GameMode);
        Assert.Null(snapshot.MapPath);
        Assert.Null(snapshot.RegionName);
        Assert.Null(snapshot.SessionDuration);
        Assert.False(snapshot.IsInGameplay);
    }

    [Fact]
    public void Unavailable_reader_clears_the_snapshot()
    {
        var reader = new FakeReader { State = GameState() };
        var provider = new SessionStateProvider(reader, new FakeClock(), TimeSpan.Zero);
        provider.Start();
        provider.Update();
        Assert.True(provider.TryGetSnapshot(out _));

        reader.State = null;
        provider.Update();

        Assert.False(provider.TryGetSnapshot(out var snapshot));
        Assert.False(snapshot.IsAvailable);
    }

    [Fact]
    public void Menu_and_pause_keep_the_session_but_not_gameplay_time()
    {
        var clock = new FakeClock();
        var reader = new FakeReader { State = GameState() };
        var provider = new SessionStateProvider(reader, clock, TimeSpan.Zero);
        provider.Start();
        provider.Update();

        clock.Elapsed = TimeSpan.FromSeconds(10);
        reader.State = GameState(2);
        provider.Update();

        Assert.True(provider.TryGetSnapshot(out var menu));
        Assert.True(menu.IsInMenu);
        Assert.False(menu.IsInGameplay);
        Assert.Equal(TimeSpan.FromSeconds(10), menu.SessionDuration);
        Assert.Equal(TimeSpan.FromSeconds(10), menu.GameplayDuration);

        clock.Elapsed = TimeSpan.FromSeconds(15);
        reader.State = GameState();
        provider.Update();

        Assert.True(provider.TryGetSnapshot(out var resumed));
        Assert.Equal(TimeSpan.FromSeconds(15), resumed.SessionDuration);
        Assert.Equal(TimeSpan.FromSeconds(10), resumed.GameplayDuration);
    }

    [Fact]
    public void Main_menu_ends_the_session_and_a_new_game_starts_another()
    {
        var clock = new FakeClock();
        var reader = new FakeReader { State = GameState() };
        var provider = new SessionStateProvider(reader, clock, TimeSpan.Zero);
        provider.Start();
        provider.Update();
        clock.Elapsed = TimeSpan.FromSeconds(5);
        provider.Update();

        reader.State = GameState(0);
        clock.Elapsed = TimeSpan.FromSeconds(6);
        provider.Update();
        Assert.True(provider.TryGetSnapshot(out var ended));
        Assert.Null(ended.SessionDuration);
        Assert.Null(ended.GameplayDuration);

        reader.State = GameState();
        clock.Elapsed = TimeSpan.FromSeconds(20);
        provider.Update();
        Assert.True(provider.TryGetSnapshot(out var restarted));
        Assert.Equal(TimeSpan.Zero, restarted.SessionDuration);
        Assert.Equal(TimeSpan.Zero, restarted.GameplayDuration);
    }

    [Fact]
    public void Map_change_keeps_the_session_and_gameplay_time()
    {
        var clock = new FakeClock();
        var reader = new FakeReader { State = GameState() };
        var provider = new SessionStateProvider(reader, clock, TimeSpan.Zero);
        provider.Start();
        provider.Update();

        var nextMap = GameState();
        nextMap.MapPath = "cave02";
        nextMap.RegionName = "cave";
        clock.Elapsed = TimeSpan.FromSeconds(5);
        reader.State = nextMap;
        provider.Update();

        Assert.True(provider.TryGetSnapshot(out var snapshot));
        Assert.Equal("cave02", snapshot.MapPath);
        Assert.Equal(TimeSpan.FromSeconds(5), snapshot.SessionDuration);
        Assert.Equal(TimeSpan.FromSeconds(5), snapshot.GameplayDuration);
    }

    [Fact]
    public void Pause_keeps_the_session_and_stops_gameplay_accumulation()
    {
        var clock = new FakeClock();
        var reader = new FakeReader { State = GameState() };
        var provider = new SessionStateProvider(reader, clock, TimeSpan.Zero);
        provider.Start();
        provider.Update();

        var paused = GameState();
        paused.IsPaused = true;
        clock.Elapsed = TimeSpan.FromSeconds(5);
        reader.State = paused;
        provider.Update();
        Assert.True(provider.TryGetSnapshot(out var pausedSnapshot));
        Assert.True(pausedSnapshot.IsPaused);
        Assert.False(pausedSnapshot.IsInGameplay);
        Assert.Equal(TimeSpan.FromSeconds(5), pausedSnapshot.SessionDuration);
        Assert.Equal(TimeSpan.FromSeconds(5), pausedSnapshot.GameplayDuration);

        clock.Elapsed = TimeSpan.FromSeconds(10);
        reader.State = GameState();
        provider.Update();
        Assert.True(provider.TryGetSnapshot(out var resumed));
        Assert.Equal(TimeSpan.FromSeconds(10), resumed.SessionDuration);
        Assert.Equal(TimeSpan.FromSeconds(5), resumed.GameplayDuration);
    }

    [Fact]
    public void Save_play_time_is_not_session_duration()
    {
        var clock = new FakeClock();
        var reader = new FakeReader { State = GameState() };
        var provider = new SessionStateProvider(reader, clock, TimeSpan.Zero);
        provider.Start();
        provider.Update();
        clock.Elapsed = TimeSpan.FromSeconds(2);
        provider.Update();

        Assert.True(provider.TryGetSnapshot(out var snapshot));
        Assert.Equal(TimeSpan.FromSeconds(2), snapshot.SessionDuration);
        Assert.Equal(TimeSpan.FromHours(1), snapshot.SavePlayTime);
        Assert.NotEqual(snapshot.SessionDuration, snapshot.SavePlayTime);
    }

    [Fact]
    public void Sampling_is_throttled_but_snapshot_remains_readable()
    {
        var clock = new FakeClock();
        var reader = new FakeReader { State = GameState() };
        var provider = new SessionStateProvider(
            reader,
            clock,
            TimeSpan.FromMilliseconds(250));
        provider.Start();
        provider.Update();
        Assert.Equal(1, reader.Reads);

        clock.Elapsed = TimeSpan.FromMilliseconds(100);
        provider.Update();
        Assert.Equal(1, reader.Reads);
        Assert.True(provider.TryGetSnapshot(out _));

        clock.Elapsed = TimeSpan.FromMilliseconds(300);
        provider.Update();
        Assert.Equal(2, reader.Reads);
    }

    [Fact]
    public void Stop_releases_the_snapshot()
    {
        var provider = new SessionStateProvider(
            new FakeReader { State = GameState() },
            new FakeClock(),
            TimeSpan.Zero);
        provider.Start();
        provider.Update();
        Assert.True(provider.TryGetSnapshot(out _));

        provider.Stop();

        Assert.False(provider.TryGetSnapshot(out var snapshot));
        Assert.False(snapshot.IsAvailable);
    }

    [Fact]
    public void Hub_returns_registered_snapshot_and_clears_on_unregister()
    {
        var provider = new SessionStateProvider(
            new FakeReader { State = GameState() },
            new FakeClock(),
            TimeSpan.Zero);
        provider.Start();
        provider.Update();
        SessionStateHub.Register(provider);

        try
        {
            Assert.True(SessionStateHub.TryGetSnapshot(out var snapshot));
            Assert.Equal(SessionGameMode.Game, snapshot.GameMode);
        }
        finally
        {
            SessionStateHub.Unregister(provider);
            provider.Stop();
        }

        Assert.False(SessionStateHub.TryGetSnapshot(out var unavailable));
        Assert.False(unavailable.IsAvailable);
    }
}
