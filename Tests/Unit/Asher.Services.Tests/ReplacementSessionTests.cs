using Asher.Patching.ContentPatcher;
using Xunit;

namespace Asher.Services.Tests;

public sealed class ReplacementSessionTests
{
    [Fact]
    public void Probe_FirstServeThenCacheHitThenUnloadThenRebuild()
    {
        var session = new ReplacementSession();
        var logs = new List<string>();
        var factoryCalls = 0;
        var first = new FakeAsset();

        var firstStatus = session.TryServe<FakeAsset>(
            "gfx/a", "assets/a.png",
            () => { factoryCalls++; return first; },
            logs.Add, logs.Add, logs.Add,
            out var servedFirst, out var conflict);

        Assert.Equal(ReplacementServeStatus.ServedNew, firstStatus);
        Assert.Same(first, servedFirst);
        Assert.Null(conflict);
        Assert.Equal(1, factoryCalls);
        Assert.Equal(1, session.CacheCount);
        Assert.Equal(1, session.OwnedCount);

        var secondStatus = session.TryServe<FakeAsset>(
            "gfx/a", "assets/a.png",
            () => { factoryCalls++; return new FakeAsset(); },
            logs.Add, logs.Add, logs.Add,
            out var servedSecond, out _);

        Assert.Equal(ReplacementServeStatus.ServedCached, secondStatus);
        Assert.Same(servedFirst, servedSecond);
        Assert.Equal(1, factoryCalls); // cache hit did not rebuild
        Assert.Contains(logs, line => line.Contains("(cached)"));

        session.Unload(logs.Add, ex => logs.Add(ex.ToString()));

        Assert.Equal(0, session.CacheCount);
        Assert.Equal(0, session.OwnedCount);
        Assert.Equal(1, first.DisposeCount);

        var rebuilt = new FakeAsset();
        var thirdStatus = session.TryServe<FakeAsset>(
            "gfx/a", "assets/a.png",
            () => rebuilt,
            logs.Add, logs.Add, logs.Add,
            out var servedThird, out _);

        Assert.Equal(ReplacementServeStatus.ServedNew, thirdStatus);
        Assert.NotSame(first, servedThird);
        Assert.Same(rebuilt, servedThird);
        Assert.Equal(1, session.CacheCount);
        Assert.Equal(1, session.OwnedCount);

        session.Unload(logs.Add, ex => logs.Add(ex.ToString()));
        Assert.Equal(1, rebuilt.DisposeCount);
    }

    [Fact]
    public void EventsAfterUnload_AreObservableAgain()
    {
        var session = new ReplacementSession();
        var logs = new List<string>();
        var asset = new FakeAsset();

        session.TryServe<FakeAsset>("gfx/a", "a", () => asset, logs.Add, logs.Add, logs.Add, out _, out _);
        session.Unload(logs.Add, ex => logs.Add(ex.ToString()));
        session.TryServe<FakeAsset>("gfx/a", "a", () => new FakeAsset(), logs.Add, logs.Add, logs.Add, out _, out _);

        Assert.Equal(2, logs.Count(line => line.Contains("Requested 'gfx/a")));
        Assert.Equal(2, logs.Count(line => line.Contains("Served 'gfx/a")));
        Assert.Contains(logs, line => line.Contains("Unload: cache=1 owned=1"));
        Assert.DoesNotContain(logs, line => line.Contains("lifecycle="));
        Assert.DoesNotContain(logs, line => line.Contains("manager=#"));
    }

    [Fact]
    public void DifferentSessions_DoNotShareCacheOrLogState()
    {
        var logsA = new List<string>();
        var logsB = new List<string>();
        var a = new FakeAsset();
        var b = new FakeAsset();
        var sessionA = new ReplacementSession();
        var sessionB = new ReplacementSession();

        sessionA.TryServe<FakeAsset>("gfx/a", "a", () => a, logsA.Add, logsA.Add, logsA.Add, out _, out _);
        sessionB.TryServe<FakeAsset>("gfx/a", "a", () => b, logsB.Add, logsB.Add, logsB.Add, out _, out _);

        Assert.Equal(1, sessionA.CacheCount);
        Assert.Equal(1, sessionB.CacheCount);
        Assert.Equal(1, sessionA.OwnedCount);
        Assert.Equal(1, sessionB.OwnedCount);
        Assert.Contains(logsA, line => line.Contains("Requested 'gfx/a"));
        Assert.Contains(logsB, line => line.Contains("Requested 'gfx/a"));

        sessionA.Unload(logsA.Add, ex => logsA.Add(ex.ToString()));

        Assert.Equal(0, sessionA.CacheCount);
        Assert.Equal(0, sessionA.OwnedCount);
        Assert.Equal(1, sessionB.CacheCount);
        Assert.Equal(1, sessionB.OwnedCount);
        Assert.Contains(logsA, line => line.Contains("Unload:"));
        Assert.DoesNotContain(logsB, line => line.Contains("Unload:"));
    }

    [Fact]
    public void TypeConflict_DoesNotRebuildAndKeepsCachedEntry()
    {
        var session = new ReplacementSession();
        var logs = new List<string>();
        var factoryCalls = 0;
        var asset = new FakeAsset();

        session.TryServe<FakeAsset>("gfx/a", "a", () => asset, logs.Add, logs.Add, logs.Add, out _, out _);

        var status = session.TryServe<OtherAsset>(
            "gfx/a", "a",
            () => { factoryCalls++; return new FakeAsset(); },
            logs.Add, logs.Add, logs.Add,
            out _, out var conflict);

        Assert.Equal(ReplacementServeStatus.TypeConflict, status);
        Assert.IsType<FakeAsset>(conflict);
        Assert.Equal(0, factoryCalls);
        Assert.Equal(1, session.CacheCount);
        Assert.Contains(logs, line => line.Contains("Cached replacement for 'gfx/a'"));
    }

    [Fact]
    public void NotUsable_DoesNotCacheOrTrack()
    {
        var session = new ReplacementSession();
        var logs = new List<string>();

        var status = session.TryServe<FakeAsset>(
            "gfx/a", "a", () => new object(), logs.Add, logs.Add, logs.Add, out _, out _);

        Assert.Equal(ReplacementServeStatus.NotUsable, status);
        Assert.Equal(0, session.CacheCount);
        Assert.Equal(0, session.OwnedCount);
        Assert.Contains(logs, line => line.Contains("falling back to original"));
    }

    [Fact]
    public void DisposalFailure_IsReportedAndDoesNotAbortUnload()
    {
        var session = new ReplacementSession();
        var logs = new List<string>();
        var failing = new FakeAsset { ThrowOnDispose = true };
        var healthy = new FakeAsset();

        session.TryServe<FakeAsset>("gfx/a", "a", () => failing, logs.Add, logs.Add, logs.Add, out _, out _);
        session.TryServe<FakeAsset>("gfx/b", "b", () => healthy, logs.Add, logs.Add, logs.Add, out _, out _);

        var errors = 0;
        session.Unload(logs.Add, _ => errors++);

        Assert.Equal(1, failing.DisposeCount);
        Assert.Equal(1, healthy.DisposeCount);
        Assert.Equal(1, errors);
        Assert.Equal(0, session.CacheCount);
        Assert.Equal(0, session.OwnedCount);
        Assert.Contains(logs, line => line.Contains("Unload: cache=2 owned=2"));
    }

    [Fact]
    public void ConcurrentServe_UnderManagerLock_PreservesCacheIntegrity()
    {
        const int workers = 6;
        const int perWorker = 100;
        var session = new ReplacementSession();
        var logs = new List<string>();
        var managerLock = new object();
        var errors = 0;

        Parallel.For(0, workers, worker =>
        {
            for (var i = 0; i < perWorker; i++)
            {
                try
                {
                    lock (managerLock)
                    {
                        session.TryServe<FakeAsset>(
                            $"gfx/{worker}/{i}", "x",
                            () => new FakeAsset(),
                            logs.Add, logs.Add, _ => { Interlocked.Increment(ref errors); },
                            out _, out _);
                    }
                }
                catch
                {
                    Interlocked.Increment(ref errors);
                }
            }
        });

        Assert.Equal(0, errors);
        Assert.Equal(workers * perWorker, session.CacheCount);
        Assert.Equal(workers * perWorker, session.OwnedCount);
    }

    private class FakeAsset : IDisposable
    {
        public int DisposeCount { get; private set; }

        public bool ThrowOnDispose { get; init; }

        public void Dispose()
        {
            DisposeCount++;
            if (ThrowOnDispose)
                throw new InvalidOperationException("dispose failed");
        }
    }

    private sealed class OtherAsset
    {
    }
}
