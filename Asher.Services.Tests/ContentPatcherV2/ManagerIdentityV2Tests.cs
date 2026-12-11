using Asher.Patching.ContentPatcher.V2;

namespace Asher.Services.Tests;

/// <summary>
/// Manager identity exists so lifecycle lines can be attributed to one ContentManager even when
/// several of them share the same RootDirectory. Identity must be per instance, stable across the
/// instance's events, and must not alter disposal behaviour.
/// </summary>
public sealed class ContentPatcherV2ManagerIdentityTests
{
    [Fact]
    public void Identity_is_unique_per_instance_and_readable()
    {
        var first = ContentManagerIdentity.Next();
        var second = ContentManagerIdentity.Next();

        Assert.NotEqual(first, second);
        Assert.Matches("^CM-[0-9]{4,}$", first);
    }

    [Fact]
    public void Serve_and_unload_lines_carry_the_manager_id()
    {
        using var temp = new TempDirectory();
        var file = EffectTestData.WriteContainer(temp);
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(new EffectReplacementLoader(new FakeEffectFactory()), out var error), error);

        var entry = new AssetReplacementEntry(
            "shaders/filter", "Effect", "assets/filter.fxo", file, new Dictionary<string, object>(), 0);
        var session = new V2ReplacementSession("CM-0007");
        var info = new List<string>();
        var errors = new List<string>();

        Assert.Equal(
            V2ServeStatus.ServedNew,
            session.TryServe(
                entry.Target, entry, registry, new object(),
                info.Add, info.Add, errors.Add,
                out Microsoft.Xna.Framework.Graphics.Effect _, out _));

        session.Unload(info.Add, ex => errors.Add(ex.Message));

        Assert.Contains(info, l => l.Contains("Served") && l.Contains("managerId=CM-0007"));
        Assert.Contains(info, l => l.Contains("Requested") && l.Contains("managerId=CM-0007"));
        Assert.Contains(info, l => l.Contains("Unload start:") && l.Contains("managerId=CM-0007"));
        Assert.Contains(info, l => l.Contains("Disposed replacement") && l.Contains("managerId=CM-0007"));
        Assert.Contains(info, l => l.Contains("Unload complete:") && l.Contains("managerId=CM-0007"));
        Assert.Empty(errors);
    }

    [Fact]
    public void Two_managers_with_the_same_root_stay_distinguishable_in_logs()
    {
        using var temp = new TempDirectory();
        var file = EffectTestData.WriteContainer(temp);
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(new EffectReplacementLoader(new FakeEffectFactory()), out var error), error);

        var entry = new AssetReplacementEntry(
            "shaders/filter", "Effect", "assets/filter.fxo", file, new Dictionary<string, object>(), 0);

        var firstId = ContentManagerIdentity.Next();
        var secondId = ContentManagerIdentity.Next();
        Assert.NotEqual(firstId, secondId);

        var logs = new List<string>();
        foreach (var managerId in new[] { firstId, secondId })
        {
            var session = new V2ReplacementSession(managerId);
            session.TryServe(
                entry.Target, entry, registry, new object(),
                logs.Add, logs.Add, _ => { },
                out Microsoft.Xna.Framework.Graphics.Effect _, out _);
            session.Unload(logs.Add, _ => { });
        }

        Assert.Contains(logs, l => l.Contains("Unload start:") && l.Contains(firstId));
        Assert.Contains(logs, l => l.Contains("Unload start:") && l.Contains(secondId));
    }

    [Fact]
    public void Deferred_disposal_line_carries_the_manager_id()
    {
        var asset = new FakeDisposable();
        var loader = new FakeLoader("Song", typeof(FakeDisposable))
        {
            Value = asset,
            DisposalPolicy = new FakeDisposalPolicy { CanDisposeValue = false }
        };
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(loader, out var error), error);

        var entry = new AssetReplacementEntry(
            "voice/test", "Song", "assets/test.wma", "test.wma", new Dictionary<string, object>(), 0);
        var session = new V2ReplacementSession("CM-0042");
        var info = new List<string>();

        session.TryServe(
            entry.Target, entry, registry, new object(),
            info.Add, info.Add, _ => { },
            out FakeDisposable _, out _);
        session.Unload(info.Add, _ => { });

        Assert.Contains(info, l => l.Contains("Deferred dispose") && l.Contains("managerId=CM-0042"));
    }
}
