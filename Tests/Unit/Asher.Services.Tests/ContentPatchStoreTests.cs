using Asher.Services.ContentPatcher;
using Asher.Services.Implementations;
using Asher.Services.Interfaces;
using Xunit;

namespace Asher.Services.Tests;

public sealed class ContentPatchStoreTests
{
    [Theory]
    [InlineData("Content/gfx/ui/logo.xnb", "gfx/ui/logo")]
    [InlineData("gfx\\ui\\logo.xnb", "gfx/ui/logo")]
    [InlineData("/gfx/ui/logo", "gfx/ui/logo")]
    [InlineData("gfx/ui/logo", "gfx/ui/logo")]
    [InlineData("Content\\gfx\\ui\\logo.xnb", "gfx/ui/logo")]
    [InlineData("content/GFX/UI/Logo.XNB", "GFX/UI/Logo")]
    [InlineData("  Content/gfx/ui/logo.xnb  ", "gfx/ui/logo")]
    public void NormalizeTarget_StripsPrefixAndExtension(string input, string expected)
    {
        Assert.Equal(expected, ContentPatchStore.NormalizeTarget(input));
    }

    [Fact]
    public void NormalizeTarget_EmptyInputReturnsEmpty()
    {
        Assert.Equal(string.Empty, ContentPatchStore.NormalizeTarget("   "));
    }

    [Fact]
    public void BuildAssetFileName_DefaultsToPngWhenSourceHasNoExtension()
    {
        var name = ContentPatchStore.BuildAssetFileName("Content/gfx/ui/logo.xnb", string.Empty);
        Assert.Equal("gfx_ui_logo.png", name);
    }

    [Fact]
    public void ResolveAssetPath_AcceptsNestedPathInsideAssets()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder();

        var resolved = ContentPatchStore.ResolveAssetPath(game, "assets/gfx/ui/logo.png");

        Assert.Equal(
            Path.Combine(ContentPatchStore.GetPatchesFolder(game), "assets", "gfx", "ui", "logo.png"),
            resolved);
    }

    [Fact]
    public void ResolveAssetPath_RejectsParentTraversal()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder();

        Assert.Throws<InvalidOperationException>(
            () => ContentPatchStore.ResolveAssetPath(game, "assets/../../escape.png"));
    }

    [Fact]
    public void ResolveAssetPath_RejectsEmptyPath()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder();

        Assert.Throws<InvalidOperationException>(
            () => ContentPatchStore.ResolveAssetPath(game, string.Empty));
    }

    [Fact]
    public void ResolveAssetPath_RejectsAbsolutePath()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder();

        Assert.Throws<InvalidOperationException>(
            () => ContentPatchStore.ResolveAssetPath(game, @"X:\Windows\win.ini"));
    }

    [Fact]
    public void BuildAssetFileName_FlattensSlashesAndKeepsExtension()
    {
        var name = ContentPatchStore.BuildAssetFileName("gfx/ui/logo", ".png");
        Assert.Equal("gfx_ui_logo.png", name);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsEntries()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder();

        var config = new ContentPatchConfig();
        config.Changes.Add(new ContentPatchEntry
        {
            Target = "gfx/ui/logo",
            FromFile = "assets/gfx_ui_logo.png"
        });

        ContentPatchStore.Save(game, config);
        var loaded = ContentPatchStore.Load(game);

        Assert.Single(loaded.Changes);
        Assert.Equal("gfx/ui/logo", loaded.Changes[0].Target);
        Assert.Equal("assets/gfx_ui_logo.png", loaded.Changes[0].FromFile);
        Assert.True(loaded.Changes[0].Enabled);
    }

    [Fact]
    public void Load_ThrowsOnMalformedConfigInsteadOfReturningEmptyConfig()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder();
        Directory.CreateDirectory(ContentPatchStore.GetPatchesFolder(game));
        File.WriteAllText(ContentPatchStore.GetConfigPath(game), "{ broken");

        Assert.ThrowsAny<System.Text.Json.JsonException>(() => ContentPatchStore.Load(game));
    }

    [Fact]
    public void Save_leavesNoTemporaryFileBehind()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder();

        ContentPatchStore.Save(game, new ContentPatchConfig());

        Assert.Empty(Directory.GetFiles(ContentPatchStore.GetPatchesFolder(game), "*.tmp"));
    }

    [Fact]
    public void ResolveAssetPath_RejectsTraversal()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder();

        Assert.Throws<InvalidOperationException>(
            () => ContentPatchStore.ResolveAssetPath(game, "../escape.png"));
    }

    [Fact]
    public async Task AddReplacement_CopiesAssetAndUpsertsEntry()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder();
        var source = temp.WriteFile("source/logo.png", "fake-image");

        var service = new ContentPatcherService(new StubLaunchService(game));

        Assert.True(await service.AddReplacementAsync("gfx/ui/logo", source));

        var expectedAsset = Path.Combine(
            ContentPatchStore.GetAssetsFolder(game), "gfx_ui_logo.png");
        Assert.True(File.Exists(expectedAsset));

        var replacements = await service.GetReplacementsAsync();
        var entry = Assert.Single(replacements);
        Assert.Equal("gfx/ui/logo", entry.Target);
        Assert.Equal("assets/gfx_ui_logo.png", entry.FromFile);
        Assert.True(entry.IsEnabled);

        Assert.True(await service.SetReplacementEnabledAsync("gfx/ui/logo", false));
        Assert.False((await service.GetReplacementsAsync()).Single().IsEnabled);

        Assert.True(await service.RemoveReplacementAsync("gfx/ui/logo"));
        Assert.Empty(await service.GetReplacementsAsync());
        Assert.False(File.Exists(expectedAsset));
    }

    private sealed class StubLaunchService : IGameLaunchService
    {
        private readonly string _gameFolder;

        public StubLaunchService(string gameFolder) => _gameFolder = gameFolder;

        public string? ResolveGameFolderPath() => _gameFolder;

        public bool TryLaunchGame(out string? errorMessage)
        {
            errorMessage = null;
            return true;
        }
    }
}
