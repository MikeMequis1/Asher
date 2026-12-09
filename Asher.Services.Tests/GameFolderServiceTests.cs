using Asher.Services.Implementations;
using Asher.Services.Interfaces;

namespace Asher.Services.Tests;

public class GameFolderServiceTests
{
    private sealed class FakeDiscovery : IGameFolderDiscovery
    {
        private readonly GameFolderCandidate[] _candidates;

        public FakeDiscovery(params GameFolderCandidate[] candidates) => _candidates = candidates;

        public IEnumerable<GameFolderCandidate> EnumerateGameFolderCandidates() => _candidates;
    }

    [Fact]
    public void DetectGameFolders_returns_distinct_existing_paths()
    {
        using var temp = new TempDirectory();
        var valid = temp.CreateDirectory("valid");
        temp.WriteFile(Path.Combine("valid", "DustAET.exe"), string.Empty);
        var other = temp.CreateDirectory("other");
        temp.WriteFile(Path.Combine("other", "DustAET.exe"), string.Empty);

        var service = new GameFolderService(new FakeDiscovery(
            new GameFolderCandidate(valid, "Steam"),
            new GameFolderCandidate(valid, "Installed"),
            new GameFolderCandidate(other, "GOG"),
            new GameFolderCandidate(Path.Combine(temp.Root, "missing"), "Search")));

        var folders = service.DetectGameFolders();

        Assert.Equal(2, folders.Count);
        Assert.Equal(valid, folders[0].Path);
        Assert.Equal("Steam", folders[0].Source);
        Assert.All(folders, folder => Assert.True(folder.IsValid));
    }

    [Fact]
    public void DetectGameFolders_marks_invalid_folder_but_keeps_it()
    {
        using var temp = new TempDirectory();
        var invalid = temp.CreateDirectory("invalid");
        var valid = temp.CreateDirectory("valid");
        temp.WriteFile(Path.Combine("valid", "DustAET.exe"), string.Empty);

        var service = new GameFolderService(new FakeDiscovery(
            new GameFolderCandidate(invalid, "Manual"),
            new GameFolderCandidate(valid, "Steam")));

        var folders = service.DetectGameFolders();

        Assert.Equal(2, folders.Count);
        Assert.False(folders[0].IsValid);
        Assert.True(folders[1].IsValid);
    }

    [Fact]
    public void DetectGameFolders_preserves_discovery_order()
    {
        using var temp = new TempDirectory();
        var first = temp.CreateDirectory("first");
        temp.WriteFile(Path.Combine("first", "DustAET.exe"), string.Empty);
        var second = temp.CreateDirectory("second");
        temp.WriteFile(Path.Combine("second", "DustAET.exe"), string.Empty);

        var service = new GameFolderService(new FakeDiscovery(
            new GameFolderCandidate(first, "Steam"),
            new GameFolderCandidate(second, "GOG")));

        var folders = service.DetectGameFolders();

        Assert.Equal(new[] { first, second }, folders.Select(folder => folder.Path));
    }
}
