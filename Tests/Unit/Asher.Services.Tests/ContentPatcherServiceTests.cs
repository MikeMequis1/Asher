using Asher.Services.ContentPatcher;
using Asher.Services.Implementations;
using Asher.Services.Interfaces;

namespace Asher.Services.Tests;

public class ContentPatcherServiceTests
{
    private sealed class StubLaunchService : IGameLaunchService
    {
        public StubLaunchService(string gameFolder) => GameFolder = gameFolder;

        public string GameFolder { get; set; }

        public string? ResolveGameFolderPath() => GameFolder;
        public bool TryLaunchGame(out string? errorMessage)
        {
            errorMessage = null;
            return true;
        }
    }

    [Fact]
    public async Task Adding_the_same_target_twice_keeps_the_new_asset()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var first = temp.WriteFile("first.png", "first-bytes");
        var second = temp.WriteFile("second.png", "second-bytes");

        var service = new ContentPatcherService(new StubLaunchService(game));

        Assert.True(await service.AddReplacementAsync("gfx/ui/main_menu", first));
        Assert.True(await service.AddReplacementAsync("gfx/ui/main_menu", second));

        var assetPath = Path.Combine(ContentPatchStore.GetAssetsFolder(game), "gfx_ui_main_menu.png");
        Assert.True(File.Exists(assetPath));
        Assert.Equal("second-bytes", File.ReadAllText(assetPath));
    }

    [Fact]
    public async Task Switching_installations_targets_the_new_game_folder_only()
    {
        using var temp = new TempDirectory();
        var firstGame = temp.CreateDirectory("first");
        var secondGame = temp.CreateDirectory("second");
        var first = temp.WriteFile("first.png", "first-bytes");
        var second = temp.WriteFile("second.png", "second-bytes");
        var launch = new StubLaunchService(firstGame);
        var service = new ContentPatcherService(launch);

        Assert.True(await service.AddReplacementAsync("gfx/ui/main_menu", first));
        launch.GameFolder = secondGame;
        Assert.True(await service.AddReplacementAsync("gfx/ui/main_menu", second));

        Assert.Equal(
            "first-bytes",
            File.ReadAllText(Path.Combine(ContentPatchStore.GetAssetsFolder(firstGame), "gfx_ui_main_menu.png")));
        Assert.Equal(
            "second-bytes",
            File.ReadAllText(Path.Combine(ContentPatchStore.GetAssetsFolder(secondGame), "gfx_ui_main_menu.png")));
        Assert.Single((await service.GetReplacementsAsync()));
        Assert.Equal(
            "second-bytes",
            File.ReadAllText(Path.Combine(ContentPatchStore.GetAssetsFolder(secondGame), "gfx_ui_main_menu.png")));
    }

    [Fact]
    public async Task Add_from_a_file_already_inside_assets_references_it_without_copying()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var assets = ContentPatchStore.GetAssetsFolder(game);
        Directory.CreateDirectory(assets);
        var existingAsset = Path.Combine(assets, "custom.png");
        File.WriteAllText(existingAsset, "custom-bytes");
        var service = new ContentPatcherService(new StubLaunchService(game));

        Assert.True(await service.AddReplacementAsync("gfx/ui/main_menu", existingAsset));

        var replacement = Assert.Single(await service.GetReplacementsAsync());
        Assert.Equal("assets/custom.png", replacement.FromFile);
        Assert.True(File.Exists(existingAsset));
        Assert.Equal("custom-bytes", File.ReadAllText(existingAsset));
    }

    [Fact]
    public async Task Update_replacement_changes_fields_without_duplicating_the_entry()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var first = temp.WriteFile("first.png", "first-bytes");
        var second = temp.WriteFile("second.png", "second-bytes");
        var service = new ContentPatcherService(new StubLaunchService(game));
        Assert.True(await service.AddReplacementAsync("gfx/ui/old", first));

        Assert.True(await service.UpdateReplacementAsync(
            "gfx/ui/old",
            "gfx/ui/new",
            second,
            enabled: false));

        var replacement = Assert.Single(await service.GetReplacementsAsync());
        Assert.Equal("gfx/ui/new", replacement.Target);
        Assert.False(replacement.IsEnabled);
        Assert.Equal("second-bytes", File.ReadAllText(
            ContentPatchStore.ResolveAssetPath(game, replacement.FromFile)));
        Assert.False(File.Exists(Path.Combine(
            ContentPatchStore.GetAssetsFolder(game),
            "gfx_ui_old.png")));
    }

    [Fact]
    public async Task Update_rejects_a_target_used_by_another_entry()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var first = temp.WriteFile("first.png", "first-bytes");
        var second = temp.WriteFile("second.png", "second-bytes");
        var service = new ContentPatcherService(new StubLaunchService(game));
        Assert.True(await service.AddReplacementAsync("gfx/ui/a", first));
        Assert.True(await service.AddReplacementAsync("gfx/ui/b", second));

        Assert.False(await service.UpdateReplacementAsync(
            "gfx/ui/a",
            "gfx/ui/b",
            null,
            enabled: true));

        var replacements = await service.GetReplacementsAsync();
        Assert.Equal(new[] { "gfx/ui/a", "gfx/ui/b" }, replacements.Select(r => r.Target));
    }

    [Fact]
    public async Task Update_enabled_only_keeps_the_asset()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var source = temp.WriteFile("source.png", "bytes");
        var service = new ContentPatcherService(new StubLaunchService(game));
        Assert.True(await service.AddReplacementAsync("gfx/ui/main_menu", source));
        var before = Assert.Single(await service.GetReplacementsAsync());

        Assert.True(await service.UpdateReplacementAsync(
            before.Target,
            before.Target,
            null,
            enabled: false));

        var after = Assert.Single(await service.GetReplacementsAsync());
        Assert.Equal(before.FromFile, after.FromFile);
        Assert.False(after.IsEnabled);
        Assert.True(File.Exists(ContentPatchStore.ResolveAssetPath(game, after.FromFile)));
    }

    [Fact]
    public async Task Update_accepts_a_source_already_inside_assets()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var original = temp.WriteFile("original.png", "original-bytes");
        var assets = ContentPatchStore.GetAssetsFolder(game);
        Directory.CreateDirectory(assets);
        var existingAsset = Path.Combine(assets, "selected.png");
        File.WriteAllText(existingAsset, "selected-bytes");
        var service = new ContentPatcherService(new StubLaunchService(game));
        Assert.True(await service.AddReplacementAsync("gfx/ui/main_menu", original));

        Assert.True(await service.UpdateReplacementAsync(
            "gfx/ui/main_menu",
            "gfx/ui/main_menu",
            existingAsset,
            enabled: true));

        var replacement = Assert.Single(await service.GetReplacementsAsync());
        Assert.Equal("assets/selected.png", replacement.FromFile);
        Assert.True(File.Exists(existingAsset));
        Assert.Equal("selected-bytes", File.ReadAllText(existingAsset));
    }

    [Fact]
    public async Task Update_with_missing_source_leaves_the_manifest_unchanged()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var source = temp.WriteFile("source.png", "bytes");
        var service = new ContentPatcherService(new StubLaunchService(game));
        Assert.True(await service.AddReplacementAsync("gfx/ui/main_menu", source));
        var manifestBefore = File.ReadAllText(ContentPatchStore.GetConfigPath(game));

        Assert.False(await service.UpdateReplacementAsync(
            "gfx/ui/main_menu",
            "gfx/ui/changed",
            Path.Combine(temp.Root, "missing.png"),
            enabled: true));

        Assert.Equal(manifestBefore, File.ReadAllText(ContentPatchStore.GetConfigPath(game)));
    }

    [Fact]
    public async Task Removing_one_entry_keeps_an_asset_shared_by_another()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var assets = ContentPatchStore.GetAssetsFolder(game);
        Directory.CreateDirectory(assets);
        var shared = Path.Combine(assets, "shared.png");
        File.WriteAllText(shared, "shared-bytes");
        ContentPatchStore.Save(game, new ContentPatchConfig
        {
            Changes =
            {
                new ContentPatchEntry { Action = "Load", Target = "gfx/ui/a", FromFile = "assets/shared.png", Enabled = true },
                new ContentPatchEntry { Action = "Load", Target = "gfx/ui/b", FromFile = "assets/shared.png", Enabled = true }
            }
        });
        var service = new ContentPatcherService(new StubLaunchService(game));

        Assert.True(await service.RemoveReplacementAsync("gfx/ui/a"));

        Assert.True(File.Exists(shared));
        var remaining = Assert.Single(await service.GetReplacementsAsync());
        Assert.Equal("gfx/ui/b", remaining.Target);
    }

    [Fact]
    public async Task V2_manifest_blocks_v1_edits_and_is_preserved()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var source = temp.WriteFile("source.png", "bytes");
        var patches = ContentPatchStore.GetPatchesFolder(game);
        Directory.CreateDirectory(patches);
        var v2Path = Path.Combine(patches, "content-v2.json");
        const string v2Content = "{\"schemaVersion\":2,\"assets\":[]}";
        File.WriteAllText(v2Path, v2Content);
        var v1Path = ContentPatchStore.GetConfigPath(game);
        const string v1Content = "{\"changes\":[{\"action\":\"Load\",\"target\":\"gfx/ui/a\",\"fromFile\":\"assets/a.png\",\"enabled\":true}]}";
        File.WriteAllText(v1Path, v1Content);
        var service = new ContentPatcherService(new StubLaunchService(game));

        var state = service.GetState();

        Assert.True(state.V1ManifestPresent);
        Assert.True(state.V2ManifestPresent);
        Assert.True(state.V2Active);
        Assert.Contains("content-v2.json", state.Message);
        Assert.Empty(await service.GetReplacementsAsync());
        Assert.False(await service.AddReplacementAsync("gfx/ui/new", source));
        Assert.False(await service.UpdateReplacementAsync("gfx/ui/a", "gfx/ui/b", null, true));
        Assert.False(await service.RemoveReplacementAsync("gfx/ui/a"));
        Assert.False(await service.SetReplacementEnabledAsync("gfx/ui/a", false));
        Assert.Equal(v2Content, File.ReadAllText(v2Path));
        Assert.Equal(v1Content, File.ReadAllText(v1Path));
    }

    [Fact]
    public void V1_manifest_state_is_reported_without_v2()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        Directory.CreateDirectory(ContentPatchStore.GetPatchesFolder(game));
        File.WriteAllText(ContentPatchStore.GetConfigPath(game), "{\"changes\":[]}");
        var service = new ContentPatcherService(new StubLaunchService(game));

        var state = service.GetState();

        Assert.True(state.V1ManifestPresent);
        Assert.False(state.V2ManifestPresent);
        Assert.False(state.V2Active);
    }
}
