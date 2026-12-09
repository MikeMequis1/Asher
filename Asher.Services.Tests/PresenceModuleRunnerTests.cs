using System.Collections.Concurrent;
using System.Threading;
using Asher.Patching.RichPresence;
using Asher.SDK.Session;

namespace Asher.Services.Tests;

public sealed class PresenceModuleRunnerTests
{
    private sealed class RunnerTransport : IPresenceTransport
    {
        public bool Connected { get; private set; }
        public int ConnectCalls { get; private set; }
        public int DisconnectCalls { get; private set; }
        public int SendCalls { get; private set; }
        public PresenceActivity? LastActivity { get; private set; }

        public bool IsConnected => Connected;

        public bool Connect()
        {
            ConnectCalls++;
            Connected = true;
            return true;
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
            return PresenceSendResult.Sent();
        }
    }

    private sealed class MutableClock
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch.AddSeconds(100);
    }

    private sealed class MutableUtc
    {
        public DateTime Now { get; set; } = new(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
    }

    private static PresenceConfig Config(bool enabled = true, bool showProgress = false) =>
        PresenceConfig.Parse("{}", _ => new PresenceConfig.GameplayConfig
        {
            RichPresenceEnabled = enabled,
            UiLanguage = "en-US",
            RichPresenceShowRegion = true,
            RichPresenceShowLevel = true,
            RichPresenceShowProgress = showProgress,
            RichPresenceShowGold = false,
            RichPresenceShowQuests = false,
            RichPresenceShowTimer = true
        }).Config;

    private static SessionSnapshot Game(string region = "The Glade") =>
        new SessionSnapshot.Builder
        {
            IsAvailable = true,
            GameMode = SessionGameMode.Game,
            RegionName = region,
            RegionDisplayName = region,
            Level = 24,
            CompletionPercentage = 62.5,
            SessionDuration = TimeSpan.FromSeconds(10)
        }.Build();

    private static PresenceModuleRunner CreateRunner(
        RunnerTransport transport,
        MutableClock clock,
        Func<PresenceConfigLoadResult> loadConfig,
        Func<SessionSnapshot> snapshot,
        Action<string>? log = null,
        Func<DateTime>? utcNow = null)
    {
        return new PresenceModuleRunner(
            config => new PresenceService(
                () => snapshot(),
                transport,
                new PresenceComposer(),
                config.Language,
                TimeSpan.FromSeconds(1),
                message => log?.Invoke(message),
                clock: () => clock.Now,
                enabled: config.Enabled,
                options: config.ToOptions()),
            loadConfig,
            message => log?.Invoke(message),
            pollInterval: TimeSpan.FromMilliseconds(20),
            configInterval: TimeSpan.FromMilliseconds(20),
            utcNow: utcNow);
    }

    [Fact]
    public void Start_and_stop_manage_the_service()
    {
        var transport = new RunnerTransport();
        var clock = new MutableClock();
        var runner = CreateRunner(
            transport,
            clock,
            () => PresenceConfigLoadResult.Ok(Config()),
            () => Game());

        runner.Start();
        Assert.True(runner.IsRunning);
        Assert.NotNull(runner.Service);
        Assert.True(SpinWait.SpinUntil(() => transport.SendCalls > 0, 1000));

        runner.Stop();
        Assert.False(runner.IsRunning);
        Assert.False(transport.Connected);
        Assert.True(transport.DisconnectCalls >= 1);
    }

    [Fact]
    public void Disabled_config_can_be_enabled_dynamically()
    {
        var transport = new RunnerTransport();
        var clock = new MutableClock();
        var current = Config(enabled: false);
        var runner = CreateRunner(
            transport,
            clock,
            () => PresenceConfigLoadResult.Ok(current),
            () => Game());

        runner.Start();
        Thread.Sleep(100);
        Assert.Equal(0, transport.SendCalls);

        current = Config(enabled: true);
        Assert.True(SpinWait.SpinUntil(() => transport.SendCalls > 0, 1000));

        runner.Stop();
    }

    [Fact]
    public void Config_failure_keeps_last_valid_options()
    {
        var transport = new RunnerTransport();
        var clock = new MutableClock();
        var state = Game("The Glade");
        var loadResult = PresenceConfigLoadResult.Ok(Config(showProgress: true));
        var runner = CreateRunner(
            transport,
            clock,
            () => loadResult,
            () => state);

        runner.Start();
        Assert.True(SpinWait.SpinUntil(() => transport.SendCalls > 0, 1000));
        Assert.Contains("%", transport.LastActivity!.State);

        loadResult = PresenceConfigLoadResult.Failed("transient");
        clock.Now = clock.Now.AddSeconds(2);
        state = Game("Aurora Village");

        Assert.True(SpinWait.SpinUntil(() => transport.SendCalls > 1, 1000));
        Assert.Contains("%", transport.LastActivity!.State);
        Assert.True(runner.LastConfig.ShowProgress);

        runner.Stop();
    }

    [Fact]
    public void Config_error_log_is_throttled()
    {
        var transport = new RunnerTransport();
        var clock = new MutableClock();
        var utc = new MutableUtc();
        var logs = new ConcurrentQueue<string>();
        var runner = CreateRunner(
            transport,
            clock,
            () => PresenceConfigLoadResult.Failed("transient"),
            () => Game(),
            logs.Enqueue,
            () => utc.Now);

        runner.Start();
        Thread.Sleep(100);
        Assert.Equal(1, logs.Count(message => message.Contains("config read failed")));

        utc.Now = utc.Now.AddSeconds(31);
        Thread.Sleep(100);
        Assert.Equal(2, logs.Count(message => message.Contains("config read failed")));

        utc.Now = utc.Now.AddSeconds(1);
        Thread.Sleep(100);
        Assert.Equal(2, logs.Count(message => message.Contains("config read failed")));

        runner.Stop();
    }

    [Fact]
    public void Start_with_config_failure_still_runs()
    {
        var transport = new RunnerTransport();
        var clock = new MutableClock();
        var runner = CreateRunner(
            transport,
            clock,
            () => PresenceConfigLoadResult.Failed("bad config"),
            () => Game());

        runner.Start();
        Assert.True(runner.IsRunning);
        Assert.NotNull(runner.Service);

        runner.Stop();
        Assert.False(runner.IsRunning);
    }
}
