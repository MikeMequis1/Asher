using Asher.Patching.ContentPatcher;

namespace Asher.Services.Tests;

public sealed class ReplacementOwnershipTests
{
    [Fact]
    public void TrackSameReferenceTwiceCountsOnce()
    {
        var ownership = new ReplacementOwnership();
        var item = new FakeDisposable();

        ownership.Track(item);
        ownership.Track(item);

        Assert.Equal(1, ownership.Count);
    }

    [Fact]
    public void DisposeAllDisposesEachOnceAndClearsRegistry()
    {
        var ownership = new ReplacementOwnership();
        var first = new FakeDisposable();
        var second = new FakeDisposable();
        ownership.Track(first);
        ownership.Track(second);

        ownership.DisposeAll(_ => { });

        Assert.Equal(1, first.DisposeCount);
        Assert.Equal(1, second.DisposeCount);
        Assert.Equal(0, ownership.Count);

        ownership.DisposeAll(_ => { });
        Assert.Equal(1, first.DisposeCount);
        Assert.Equal(1, second.DisposeCount);
    }

    [Fact]
    public void DisposeAllContinuesAfterFailureAndReportsEveryFailure()
    {
        var ownership = new ReplacementOwnership();
        var failing = new FakeDisposable { ThrowOnDispose = true };
        var succeeding = new FakeDisposable();
        ownership.Track(failing);
        ownership.Track(succeeding);
        var errors = new List<Exception>();

        ownership.DisposeAll(errors.Add);

        Assert.Equal(1, failing.DisposeCount);
        Assert.Equal(1, succeeding.DisposeCount);
        Assert.Single(errors);
        Assert.Equal(0, ownership.Count);
    }

    [Fact]
    public void DisposeAllAllowsReloadAfterUnload()
    {
        var ownership = new ReplacementOwnership();
        var first = new FakeDisposable();
        ownership.Track(first);
        ownership.DisposeAll(_ => { });

        var reloaded = new FakeDisposable();
        ownership.Track(reloaded);
        Assert.Equal(1, ownership.Count);

        ownership.DisposeAll(_ => { });
        Assert.Equal(1, reloaded.DisposeCount);
    }

    [Fact]
    public void TrackObjectsWithEqualOverridesAreTreatedAsDistinctReferences()
    {
        var ownership = new ReplacementOwnership();
        var first = new AlwaysEqualDisposable();
        var second = new AlwaysEqualDisposable();
        Assert.True(first.Equals(second));

        ownership.Track(first);
        ownership.Track(second);
        Assert.Equal(2, ownership.Count);

        ownership.DisposeAll(_ => { });
        Assert.Equal(1, first.DisposeCount);
        Assert.Equal(1, second.DisposeCount);
    }

    [Fact]
    public void DisposeAllDoesNotDisposeUnregisteredObjects()
    {
        var ownership = new ReplacementOwnership();
        var tracked = new FakeDisposable();
        var untracked = new FakeDisposable();
        ownership.Track(tracked);

        ownership.DisposeAll(_ => { });

        Assert.Equal(1, tracked.DisposeCount);
        Assert.Equal(0, untracked.DisposeCount);
    }

    [Fact]
    public void DisposeAllThrowingCallbackDoesNotInterruptRemainingDisposals()
    {
        var ownership = new ReplacementOwnership();
        var first = new FakeDisposable { ThrowOnDispose = true };
        var second = new FakeDisposable { ThrowOnDispose = true };
        ownership.Track(first);
        ownership.Track(second);

        ownership.DisposeAll(_ => throw new InvalidOperationException("logging failed"));

        Assert.Equal(1, first.DisposeCount);
        Assert.Equal(1, second.DisposeCount);
    }

    private class FakeDisposable : IDisposable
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

    private sealed class AlwaysEqualDisposable : FakeDisposable, IEquatable<AlwaysEqualDisposable>
    {
        public bool Equals(AlwaysEqualDisposable? other) => true;

        public override bool Equals(object? obj) => obj is AlwaysEqualDisposable;

        public override int GetHashCode() => 1;
    }
}
