using System.Diagnostics;
using Asher.Patching.ContentPatcher.V2;

namespace Asher.Services.Tests;

public sealed class ContentPatcherV2ManifestTests
{
    private static string CreatePatchesRoot(TempDirectory temp, params string[] files)
    {
        var root = Path.Combine(temp.Root, "patches");
        Directory.CreateDirectory(root);
        foreach (var file in files)
        {
            var path = Path.Combine(root, file.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
        }
        return root;
    }

    [Fact]
    public void V1_manifest_is_accepted_and_defaults_to_texture2d()
    {
        using var temp = new TempDirectory();
        var root = CreatePatchesRoot(temp, "assets/main_menu.png");
        var json = """
        {
          "Format": "1.0.0",
          "Changes": [
            { "Action": "Load", "Target": "gfx/ui/main_menu", "FromFile": "assets/main_menu.png", "Enabled": true }
          ]
        }
        """;

        var result = AssetManifestParser.Parse(json, root);

        Assert.Equal(1, result.ManifestVersion);
        Assert.Single(result.Entries);
        Assert.Equal("Texture2D", result.Entries[0].TypeName);
        Assert.Equal("gfx/ui/main_menu", result.Entries[0].Target);
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void V2_manifest_keeps_mod_and_metadata_and_normalizes_target()
    {
        using var temp = new TempDirectory();
        var root = CreatePatchesRoot(temp, "assets/main_menu.png", "assets/narration.wma");
        var registry = new AssetLoaderRegistry();
        registry.TryRegister(new FakeLoader("Texture2D", typeof(string)), out _);
        registry.TryRegister(new FakeLoader("Song", typeof(object)), out _);

        var json = """
        {
          "manifestVersion": 2,
          "mod": { "id": "asher.test", "name": "Test", "version": "1.2.3" },
          "format": "2.0.0",
          "changes": [
            { "action": "Load", "target": "Content/gfx/ui/main_menu.xnb", "type": "Texture2D", "fromFile": "assets/main_menu.png" },
            { "action": "Load", "target": "voice/Narration/narration_000", "type": "Song", "fromFile": "assets/narration.wma", "metadata": { "durationMilliseconds": 62000 } }
          ]
        }
        """;

        var result = AssetManifestParser.Parse(json, root, registry);

        Assert.Equal(2, result.ManifestVersion);
        Assert.Equal("asher.test", result.Mod!.Id);
        Assert.Equal(2, result.Entries.Count);
        Assert.Equal("gfx/ui/main_menu", result.Entries[0].Target);
        Assert.Equal("Song", result.Entries[1].TypeName);
        // net8 shim metadata is normalized to primitives before it reaches a loader.
        Assert.Equal(62000L, result.Entries[1].Metadata!["durationMilliseconds"]);
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void Disabled_and_invalid_entries_do_not_discard_valid_ones()
    {
        using var temp = new TempDirectory();
        var root = CreatePatchesRoot(temp, "assets/a.png", "assets/b.png");
        var json = """
        {
          "manifestVersion": 2,
          "changes": [
            { "action": "Load", "target": "gfx/a", "fromFile": "assets/a.png", "enabled": false },
            { "action": "Delete", "target": "gfx/b", "fromFile": "assets/b.png" },
            { "action": "Load", "target": "", "fromFile": "assets/a.png" },
            { "action": "Load", "target": "gfx/b", "fromFile": "missing.png" },
            { "action": "Load", "target": "gfx/b", "fromFile": "assets/b.png" }
          ]
        }
        """;

        var result = AssetManifestParser.Parse(json, root);

        Assert.Single(result.Entries);
        Assert.Equal("gfx/b", result.Entries[0].Target);
        Assert.Contains(result.Diagnostics, d => d.Code == "entry_disabled");
        Assert.Contains(result.Diagnostics, d => d.Code == "action_unsupported");
        Assert.Contains(result.Diagnostics, d => d.Code == "target_invalid");
        Assert.Contains(result.Diagnostics, d => d.Code == "file_missing");
        Assert.True(result.HasErrors);
    }

    [Fact]
    public void Unknown_type_is_reported_when_a_registry_is_supplied()
    {
        using var temp = new TempDirectory();
        var root = CreatePatchesRoot(temp, "assets/a.bin");
        var registry = new AssetLoaderRegistry();
        registry.TryRegister(new FakeLoader("Texture2D", typeof(string)), out _);

        var json = """
        { "manifestVersion": 2, "changes": [
          { "action": "Load", "target": "x", "type": "Video", "fromFile": "assets/a.bin" },
          { "action": "Load", "target": "y", "type": "Texture2D", "fromFile": "assets/a.bin" }
        ] }
        """;

        var result = AssetManifestParser.Parse(json, root, registry);

        Assert.Single(result.Entries);
        Assert.Equal("y", result.Entries[0].Target);
        Assert.Contains(result.Diagnostics, d => d.Code == "type_unknown");
    }

    [Fact]
    public void Duplicate_target_keeps_the_last_enabled_entry()
    {
        using var temp = new TempDirectory();
        var root = CreatePatchesRoot(temp, "assets/a.png", "assets/b.png");
        var json = """
        { "manifestVersion": 2, "changes": [
          { "action": "Load", "target": "gfx/a", "fromFile": "assets/a.png" },
          { "action": "Load", "target": "Gfx/A", "fromFile": "assets/b.png" }
        ] }
        """;

        var result = AssetManifestParser.Parse(json, root);

        Assert.Single(result.Entries);
        Assert.EndsWith("b.png", result.Entries[0].ResolvedFile);
        Assert.Contains(result.Diagnostics, d => d.Code == "duplicate_target");
        Assert.False(result.HasErrors);
    }

    [Fact]
    public void Unsupported_version_and_malformed_json_are_fatal()
    {
        using var temp = new TempDirectory();
        var root = CreatePatchesRoot(temp);

        var version = AssetManifestParser.Parse("""{ "manifestVersion": 99, "changes": [] }""", root);
        Assert.Empty(version.Entries);
        Assert.Contains(version.Diagnostics, d => d.Code == "manifest_version_unsupported");

        var malformed = AssetManifestParser.Parse("{ not json", root);
        Assert.Empty(malformed.Entries);
        Assert.Contains(malformed.Diagnostics, d => d.Code == "manifest_invalid");
    }

    [Fact]
    public void Missing_file_can_be_tolerated_for_manifest_only_validation()
    {
        using var temp = new TempDirectory();
        var root = CreatePatchesRoot(temp);
        var json = """{ "changes": [ { "target": "gfx/a", "fromFile": "assets/missing.png" } ] }""";

        var result = AssetManifestParser.Parse(json, root, requireExistingFile: false);

        Assert.Single(result.Entries);
        Assert.False(result.HasErrors);
    }
}

public sealed class ContentPatcherV2PathTests
{
    [Fact]
    public void Containment_is_structural_not_prefix_based()
    {
        using var temp = new TempDirectory();
        var root = Path.Combine(temp.Root, "patches");
        var sibling = Path.Combine(temp.Root, "patches-Evil");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(sibling);

        Assert.True(AssetPathPolicy.IsWithin(root, Path.Combine(root, "a.png")));
        Assert.False(AssetPathPolicy.IsWithin(root, Path.Combine(sibling, "a.png")));
        Assert.Throws<AssetPathException>(() =>
            AssetPathPolicy.ResolveAssetFile(root, "../patches-Evil/a.png"));
    }

    [Fact]
    public void Absolute_and_traversal_paths_are_rejected()
    {
        using var temp = new TempDirectory();
        var root = Path.Combine(temp.Root, "patches");
        Directory.CreateDirectory(root);

        Assert.Throws<AssetPathException>(() => AssetPathPolicy.ResolveAssetFile(root, @"X:\Windows\win.ini"));
        Assert.Throws<AssetPathException>(() => AssetPathPolicy.ResolveAssetFile(root, "../outside.png"));
    }

    [Fact]
    public void ResolveAssetFile_rejects_a_junction_inside_the_patches_root()
    {
        using var temp = new TempDirectory();
        var root = Path.Combine(temp.Root, "patches");
        var outside = temp.CreateDirectory("outside");
        File.WriteAllText(Path.Combine(outside, "secret.png"), "secret");
        Directory.CreateDirectory(root);
        var link = Path.Combine(root, "link");
        if (OperatingSystem.IsWindows())
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{link}\" \"{outside}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            process!.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }
        else
        {
            Directory.CreateSymbolicLink(link, outside);
        }

        Assert.Throws<AssetPathException>(() => AssetPathPolicy.ResolveAssetFile(root, "link/secret.png"));
    }

    [Fact]
    public void Targets_are_normalized_and_validated()
    {
        string normalized;
        string error;

        Assert.True(AssetPathPolicy.TryValidateTarget(@"Content\gfx\ui\main_menu.xnb", out normalized, out error));
        Assert.Equal("gfx/ui/main_menu", normalized);

        Assert.False(AssetPathPolicy.TryValidateTarget("../evil", out _, out _));
        Assert.False(AssetPathPolicy.TryValidateTarget(@"X:\absolute", out _, out _));
        Assert.False(AssetPathPolicy.TryValidateTarget("", out _, out _));
        Assert.False(AssetPathPolicy.TryValidateTarget("gfx//empty", out _, out _));
    }
}

public sealed class ContentPatcherV2LoaderRegistryTests
{
    [Fact]
    public void Registration_resolution_and_duplicates()
    {
        var registry = new AssetLoaderRegistry();
        var texture = new FakeLoader("Texture2D", typeof(string));
        var song = new FakeLoader("Song", typeof(int));

        Assert.True(registry.TryRegister(texture, out _));
        Assert.True(registry.TryRegister(song, out _));

        Assert.Same(texture, registry.ResolveByTypeName("texture2d"));
        Assert.Same(song, registry.Resolve(typeof(int)));
        Assert.Null(registry.Resolve(typeof(Guid)));
        Assert.Equal(new[] { "Song", "Texture2D" }, registry.RegisteredTypeNames);

        Assert.False(registry.TryRegister(new FakeLoader("Texture2D", typeof(Guid)), out var error));
        Assert.Contains("already registered", error);
    }

    [Fact]
    public void Ambiguous_clr_type_is_not_resolved()
    {
        var registry = new AssetLoaderRegistry();
        registry.TryRegister(new FakeLoader("A", typeof(string)), out _);
        registry.TryRegister(new FakeLoader("B", typeof(string)), out _);

        Assert.Null(registry.Resolve(typeof(string)));
        Assert.NotNull(registry.ResolveByTypeName("A"));
    }

    [Fact]
    public void Loader_receives_context_and_owns_instance()
    {
        var loader = new FakeLoader("Texture2D", typeof(string)) { Value = "asset" };
        var registry = new AssetLoaderRegistry();
        registry.TryRegister(loader, out _);

        var resolved = registry.ResolveByTypeName("Texture2D");
        Assert.NotNull(resolved);

        object? value;
        string error;
        var ok = resolved!.TryLoad(
            new AssetLoadContext(new object(), typeof(string), "/tmp/a.png", null, _ => { }),
            out value,
            out error);

        Assert.True(ok);
        Assert.Equal("asset", value);
        Assert.True(resolved.OwnsInstance);
        Assert.Null(resolved.DisposalPolicy);
    }

}


