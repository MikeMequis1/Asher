using Asher.Patching.ContentPatcher;
using Xunit;

namespace Asher.Services.Tests;

public sealed class ReplacementCacheTests
{
    [Fact]
    public void SetThenTryGet_ReturnsSameReference()
    {
        var cache = new ReplacementCache();
        var value = new object();

        cache.Set("gfx/ui/main_menu", value);

        Assert.True(cache.TryGet<object>("gfx/ui/main_menu", out var cached, out var conflict));
        Assert.Same(value, cached);
        Assert.Null(conflict);
    }

    [Fact]
    public void TryGet_IsCaseInsensitive()
    {
        var cache = new ReplacementCache();
        var value = new object();
        cache.Set("GFX/UI/Main_Menu", value);

        Assert.True(cache.TryGet<object>("gfx/ui/main_menu", out var cached, out _));
        Assert.Same(value, cached);
    }

    [Fact]
    public void TryGet_NormalizesBackslashes()
    {
        var cache = new ReplacementCache();
        var value = new object();
        cache.Set(@"gfx\ui\main_menu", value);

        Assert.True(cache.TryGet<object>("gfx/ui/main_menu", out var cached, out _));
        Assert.Same(value, cached);
    }

    [Fact]
    public void DifferentAssets_DoNotShareEntries()
    {
        var cache = new ReplacementCache();
        var first = new object();
        var second = new object();
        cache.Set("gfx/a", first);
        cache.Set("gfx/b", second);

        Assert.True(cache.TryGet<object>("gfx/a", out var a, out _));
        Assert.True(cache.TryGet<object>("gfx/b", out var b, out _));
        Assert.Same(first, a);
        Assert.Same(second, b);
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public void TypeMismatch_ReturnsConflictWithoutOverwriting()
    {
        var cache = new ReplacementCache();
        cache.Set("gfx/a", 42);

        Assert.False(cache.TryGet<string>("gfx/a", out var value, out var conflicting));
        Assert.Null(value);
        Assert.Equal(42, conflicting);

        // The original entry stays untouched.
        Assert.True(cache.TryGet<int>("gfx/a", out var original, out _));
        Assert.Equal(42, original);
    }

    [Fact]
    public void Clear_RemovesAllEntries()
    {
        var cache = new ReplacementCache();
        cache.Set("gfx/a", new object());

        cache.Clear();

        Assert.Equal(0, cache.Count);
        Assert.False(cache.TryGet<object>("gfx/a", out _, out _));
    }

    [Fact]
    public void ReloadAfterClear_CreatesNewInstance()
    {
        var cache = new ReplacementCache();
        var first = new object();
        cache.Set("gfx/a", first);
        cache.Clear();

        var second = new object();
        cache.Set("gfx/a", second);

        Assert.True(cache.TryGet<object>("gfx/a", out var cached, out _));
        Assert.Same(second, cached);
        Assert.NotSame(first, cached);
    }

    [Fact]
    public void MissingAsset_ReturnsFalse()
    {
        var cache = new ReplacementCache();

        Assert.False(cache.TryGet<object>("gfx/missing", out _, out _));
    }

    [Fact]
    public void RepeatedCacheHits_DoNotDuplicateOwnership()
    {
        var cache = new ReplacementCache();
        var ownership = new ReplacementOwnership();
        var asset = new FakeDisposable();
        cache.Set("gfx/a", asset);

        for (var i = 0; i < 3; i++)
        {
            if (cache.TryGet<FakeDisposable>("GFX/A", out var cached, out _))
                ownership.Track(cached);
        }

        Assert.Equal(1, ownership.Count);
        ownership.DisposeAll(_ => { });
        Assert.Equal(1, asset.DisposeCount);
    }

    [Fact]
    public void Set_NullOrEmptyName_IsIgnored()
    {
        var cache = new ReplacementCache();

        cache.Set(null!, new object());
        cache.Set(string.Empty, new object());

        Assert.Equal(0, cache.Count);
        Assert.False(cache.TryGet<object>(string.Empty, out _, out _));
    }

    [Fact]
    public void Set_OverwritesSameKey_AndStaysCaseInsensitive()
    {
        var cache = new ReplacementCache();
        var first = new object();
        var second = new object();

        cache.Set("gfx/a", first);
        cache.Set("GFX/A", second);

        Assert.True(cache.TryGet<object>("gfx/a", out var cached, out _));
        Assert.Same(second, cached);
        Assert.NotSame(first, cached);
        Assert.Equal(1, cache.Count);
    }

    [Fact]
    public void ConcurrentAccess_UnderManagerLock_PreservesEveryEntry()
    {
        const int writers = 8;
        const int perWriter = 200;
        var cache = new ReplacementCache();
        var managerLock = new object();

        Parallel.For(0, writers, writer =>
        {
            for (var i = 0; i < perWriter; i++)
            {
                lock (managerLock)
                    cache.Set($"asset/{writer}/{i}", new object());
            }
        });

        Assert.Equal(writers * perWriter, cache.Count);

        var missing = 0;
        Parallel.For(0, writers, writer =>
        {
            for (var i = 0; i < perWriter; i++)
            {
                lock (managerLock)
                {
                    if (!cache.TryGet<object>($"ASSET/{writer}/{i}", out _, out _))
                        Interlocked.Increment(ref missing);
                }
            }
        });

        Assert.Equal(0, missing);

        Parallel.For(0, writers, writer =>
        {
            for (var i = 0; i < perWriter; i++)
            {
                lock (managerLock)
                {
                    cache.Set("shared", new object());
                    cache.TryGet<object>("shared", out _, out _);
                }
            }
        });

        Assert.Equal(writers * perWriter + 1, cache.Count);
    }

    private sealed class FakeDisposable : IDisposable
    {
        public int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }
}
