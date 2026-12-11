using Asher.Patching.ContentPatcher.V2;

namespace Asher.Services.Tests;

public sealed class ContentPatcherV2EffectObservabilityTests
{
    private static AssetLoadContext Context(string path, List<string> logs) =>
        new(
            new object(),
            typeof(Microsoft.Xna.Framework.Graphics.Effect),
            path,
            null,
            logs.Add,
            "shaders/filter");

    private static EffectReplacementLoader Loader(FakeEffectFactory factory) =>
        new(factory);

    [Fact]
    public void Successful_creation_logs_container_parameters_and_techniques()
    {
        using var temp = new TempDirectory();
        var file = EffectTestData.WriteContainer(temp);
        var logs = new List<string>();
        var loader = Loader(new FakeEffectFactory());

        Assert.True(loader.TryLoad(Context(file, logs), out _, out var error), error);

        Assert.Contains(logs, l => l.Contains("Effect load start") && l.Contains("shaders/filter"));
        Assert.Contains(logs, l => l.Contains("Effect container accepted") && l.Contains("bytes="));
        Assert.Contains(logs, l => l.Contains("Effect created"));
        Assert.Contains(logs, l => l.Contains("parameters='burn,saturation,r,g,b,brite'"));
        Assert.Contains(logs, l => l.Contains("techniques='Filter:1'"));
    }

    [Fact]
    public void Creation_failure_logs_the_reason_and_does_not_claim_success()
    {
        using var temp = new TempDirectory();
        var file = EffectTestData.WriteContainer(temp);
        var logs = new List<string>();
        var loader = Loader(new FakeEffectFactory { Throw = true });

        Assert.False(loader.TryLoad(Context(file, logs), out _, out var error));
        Assert.Contains("effect load failed", error);
        Assert.Contains(logs, l => l.Contains("Effect creation failed") && l.Contains("simulated load failure"));
        Assert.DoesNotContain(logs, l => l.Contains("Effect created"));
    }

    [Fact]
    public void Raw_fxo_and_invalid_metadata_are_reported_before_delivery()
    {
        using var temp = new TempDirectory();
        var logs = new List<string>();
        var raw = EffectTestData.WriteRaw(temp);
        var loader = Loader(new FakeEffectFactory());

        Assert.False(loader.TryLoad(Context(raw, logs), out _, out var rawError));
        Assert.Contains("container", rawError);
        Assert.Contains(logs, l => l.Contains("Effect container rejected"));

        var wrapped = EffectTestData.WriteContainer(temp);
        var invalidLogs = new List<string>();
        var invalid = Loader(new FakeEffectFactory
        {
            Metadata = new FakeEffectMetadata(new[] { "burn", "saturation", "r", "g", "b" }, 1, 1)
        });

        Assert.False(invalid.TryLoad(Context(wrapped, invalidLogs), out _, out var metadataError));
        Assert.Contains("brite", metadataError);
        Assert.Contains(invalidLogs, l => l.Contains("Effect created"));
        Assert.Contains(invalidLogs, l => l.Contains("Effect contract rejected") && l.Contains("brite"));
    }

    [Fact]
    public void Session_logs_cache_and_idempotent_disposal()
    {
        using var temp = new TempDirectory();
        var file = EffectTestData.WriteContainer(temp);
        var effect = new Microsoft.Xna.Framework.Graphics.Effect();
        var factory = new FakeEffectFactory { Value = effect };
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(new EffectReplacementLoader(factory), out var error), error);

        var entry = new AssetReplacementEntry(
            "shaders/filter", "Effect", "assets/filter.fxo", file, new Dictionary<string, object>(), 0);
        var session = new V2ReplacementSession();
        var info = new List<string>();
        var errors = new List<string>();

        Assert.Equal(
            V2ServeStatus.ServedNew,
            session.TryServe(
                entry.Target, entry, registry, new object(),
                info.Add, info.Add, errors.Add,
                out Microsoft.Xna.Framework.Graphics.Effect _, out _));
        Assert.Contains(info, l => l.Contains("Served") && l.Contains("new, cache=1 owned=1"));

        Assert.Equal(
            V2ServeStatus.ServedCached,
            session.TryServe(
                entry.Target, entry, registry, new object(),
                info.Add, info.Add, errors.Add,
                out Microsoft.Xna.Framework.Graphics.Effect _, out _));
        Assert.Contains(info, l => l.Contains("cached, cache=1 owned=1"));

        session.Unload(info.Add, ex => errors.Add(ex.Message));
        Assert.Contains(info, l => l.Contains("Unload start"));
        Assert.Contains(info, l => l.Contains("Disposed replacement 'Effect'"));
        Assert.Contains(info, l => l.Contains("Unload complete: disposed=1 failed=0"));

        session.Unload(info.Add, ex => errors.Add(ex.Message));
        Assert.Contains(info, l => l.Contains("Unload complete: disposed=0 failed=0"));
        Assert.Equal(1, effect.DisposeCount);
        Assert.Empty(errors);
    }

    [Fact]
    public void Session_logs_deferred_objects_and_retries_them()
    {
        var asset = new FakeDisposable();
        var policy = new FakeDisposalPolicy { CanDisposeValue = false };
        var loader = new FakeLoader("Song", typeof(FakeDisposable))
        {
            Value = asset,
            DisposalPolicy = policy
        };
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(loader, out var error), error);

        var entry = new AssetReplacementEntry(
            "voice/a", "Song", "assets/a.wma", "/tmp/a.wma", new Dictionary<string, object>(), 0);
        var session = new V2ReplacementSession();
        var info = new List<string>();

        Assert.Equal(
            V2ServeStatus.ServedNew,
            session.TryServe(
                entry.Target, entry, registry, new object(),
                info.Add, info.Add, _ => { },
                out FakeDisposable _, out _));

        session.Unload(info.Add, _ => { });
        Assert.Contains(info, l => l.Contains("Deferred dispose") && l.Contains("still in use"));
        Assert.Equal(0, asset.DisposeCount);

        policy.CanDisposeValue = true;
        session.Unload(info.Add, _ => { });
        Assert.Equal(1, asset.DisposeCount);
        Assert.Contains(info, l => l.Contains("Disposed replacement 'FakeDisposable'"));
    }

    [Fact]
    public void Session_fallback_log_contains_the_loader_cause()
    {
        using var temp = new TempDirectory();
        var file = EffectTestData.WriteContainer(temp);
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(
            new EffectReplacementLoader(new FakeEffectFactory
            {
                Metadata = new FakeEffectMetadata(new[] { "burn", "saturation", "r", "g", "b" }, 1, 1)
            }), out var error), error);

        var entry = new AssetReplacementEntry(
            "shaders/filter", "Effect", "assets/filter.fxo", file, new Dictionary<string, object>(), 0);
        var session = new V2ReplacementSession();
        var warnings = new List<string>();

        Assert.Equal(
            V2ServeStatus.NotUsable,
            session.TryServe(
                entry.Target, entry, registry, new object(),
                _ => { }, warnings.Add, _ => { },
                out Microsoft.Xna.Framework.Graphics.Effect _, out _));

        Assert.Contains(warnings, l =>
            l.Contains("Replacement not usable") &&
            l.Contains("shaders/filter") &&
            l.Contains("brite") &&
            l.Contains("falling back"));
    }
}
