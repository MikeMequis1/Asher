using System.Text.Json;
using Asher.Patching.ContentPatcher.V2;

namespace Asher.Services.Tests;

public sealed class ContentPatcherV2MetadataTests
{
    [Fact]
    public void PrimitiveDictionaryIsNormalizedRecursively()
    {
        var input = new Dictionary<string, object>
        {
            ["durationMilliseconds"] = 62000,
            ["ratio"] = 1.5,
            ["enabled"] = true,
            ["array"] = new object[] { 1, "a" },
            ["nested"] = new Dictionary<string, object> { ["k"] = 2.5 }
        };

        var normalized = AssetMetadata.Normalize(input);

        Assert.Equal(62000L, normalized["durationMilliseconds"]);
        Assert.Equal(1.5, normalized["ratio"]);
        Assert.Equal(true, normalized["enabled"]);
        var array = Assert.IsType<List<object>>(normalized["array"]);
        Assert.Equal(1L, array[0]);
        Assert.Equal("a", array[1]);
        var nested = Assert.IsType<Dictionary<string, object>>(normalized["nested"]);
        Assert.Equal(2.5, nested["k"]);
        Assert.True(AssetMetadata.TryGetInt64(normalized, "durationMilliseconds", out var duration));
        Assert.Equal(62000L, duration);
    }

    [Fact]
    public void JsonElementMetadataIsNormalizedToTheSamePrimitives()
    {
        const string json = """
        { "durationMilliseconds": 62000, "name": "x", "enabled": false,
          "array": [1, "a"], "nested": { "k": 2.5 } }
        """;

        var raw = JsonSerializer.Deserialize<Dictionary<string, object>>(json)!;
        var normalized = AssetMetadata.Normalize(raw);

        Assert.Equal(62000L, normalized["durationMilliseconds"]);
        Assert.Equal("x", normalized["name"]);
        Assert.Equal(false, normalized["enabled"]);
        var array = Assert.IsType<List<object>>(normalized["array"]);
        Assert.Equal(1L, array[0]);
        var nested = Assert.IsType<Dictionary<string, object>>(normalized["nested"]);
        Assert.Equal(2.5, nested["k"]);
    }
}

public sealed class ContentPatcherV2TextureLoaderTests
{
    [Fact]
    public void ValidTextureIsReturnedWithItsContext()
    {
        AssetLoadContext? seen = null;
        var loader = new Texture2DReplacementLoader(context =>
        {
            seen = context;
            return new Microsoft.Xna.Framework.Graphics.Texture2D();
        });

        var context = new AssetLoadContext(
            new object(),
            typeof(Microsoft.Xna.Framework.Graphics.Texture2D),
            "/tmp/a.png",
            null,
            _ => { });

        Assert.True(loader.TryLoad(context, out var value, out var error));
        Assert.Empty(error);
        Assert.Same(context, seen);
        Assert.IsType<Microsoft.Xna.Framework.Graphics.Texture2D>(value);
        Assert.Equal("Texture2D", loader.TypeName);
        Assert.True(loader.OwnsInstance);
        Assert.Null(loader.DisposalPolicy);
    }

    [Fact]
    public void FailedOrThrowingReaderFallsBack()
    {
        var loader = new Texture2DReplacementLoader(_ => null);
        var context = new AssetLoadContext(
            new object(),
            typeof(Microsoft.Xna.Framework.Graphics.Texture2D),
            "/tmp/a.png",
            null,
            _ => { });

        Assert.False(loader.TryLoad(context, out _, out var error));
        Assert.Contains("could not be created", error);

        var throwing = new Texture2DReplacementLoader(_ => throw new IOException("boom"));
        Assert.False(throwing.TryLoad(context, out _, out error));
        Assert.Contains("boom", error);
    }

    [Fact]
    public void WrongAssetTypeIsRejected()
    {
        var loader = new Texture2DReplacementLoader(_ => new object());
        var context = new AssetLoadContext(
            new object(),
            typeof(Microsoft.Xna.Framework.Media.Song),
            "/tmp/a.png",
            null,
            _ => { });

        Assert.False(loader.CanLoad(typeof(Microsoft.Xna.Framework.Media.Song)));
        Assert.False(loader.TryLoad(context, out _, out var error));
        Assert.Contains("not Texture2D", error);
    }
}

public sealed class ContentPatcherV2SongLoaderTests
{
    private static readonly byte[] AsfHeader =
    {
        0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11,
        0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C
    };

    private static string WriteAudio(TempDirectory temp, string name, byte[] header)
    {
        var path = Path.Combine(temp.Root, name);
        var bytes = new byte[header.Length + 8];
        header.CopyTo(bytes, 0);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static AssetLoadContext Context(string path, IDictionary<string, object>? metadata = null) =>
        new(
            new object(),
            typeof(Microsoft.Xna.Framework.Media.Song),
            path,
            (IReadOnlyDictionary<string, object>?)metadata,
            _ => { });

    [Fact]
    public void ValidWmaIsCreatedWithMetadataDuration()
    {
        using var temp = new TempDirectory();
        var file = WriteAudio(temp, "narration.wma", AsfHeader);
        var factory = new FakeSongFactory();
        var loader = new SongReplacementLoader(factory, new FakeSongPlayback());

        var ok = loader.TryLoad(
            Context(file, new Dictionary<string, object> { ["durationMilliseconds"] = 12_345 }),
            out var value,
            out var error);

        Assert.True(ok, error);
        Assert.IsType<Microsoft.Xna.Framework.Media.Song>(value);
        Assert.Equal(TimeSpan.FromMilliseconds(12_345), factory.LastDuration);
        Assert.Equal(file, factory.LastPath);
    }

    [Fact]
    public void MissingMetadataUsesTheDefaultDuration()
    {
        using var temp = new TempDirectory();
        var file = WriteAudio(temp, "narration.wma", AsfHeader);
        var factory = new FakeSongFactory();
        var loader = new SongReplacementLoader(factory, new FakeSongPlayback());

        Assert.True(loader.TryLoad(Context(file), out _, out var error), error);
        Assert.Equal(
            TimeSpan.FromMilliseconds(SongReplacementLoader.DefaultDurationMilliseconds),
            factory.LastDuration);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData(0)]
    [InlineData(-5)]
    public void InvalidDurationMetadataIsRejected(object configured)
    {
        using var temp = new TempDirectory();
        var file = WriteAudio(temp, "narration.wma", AsfHeader);
        var factory = new FakeSongFactory();
        var loader = new SongReplacementLoader(factory, new FakeSongPlayback());

        var ok = loader.TryLoad(
            Context(file, new Dictionary<string, object> { ["durationMilliseconds"] = configured }),
            out _,
            out var error);

        Assert.False(ok);
        Assert.Contains("durationMilliseconds", error);
        Assert.Null(factory.LastPath);
    }

    [Fact]
    public void InvalidOrUnsupportedAudioIsRejected()
    {
        using var temp = new TempDirectory();
        var wrongHeader = WriteAudio(temp, "wrong.wma", new byte[] { 1, 2, 3, 4 });
        var wrongExtension = WriteAudio(temp, "sound.ogg", AsfHeader);
        var factory = new FakeSongFactory();
        var loader = new SongReplacementLoader(factory, new FakeSongPlayback());

        Assert.False(loader.TryLoad(Context(wrongHeader), out _, out var error));
        Assert.Contains("invalid audio", error);
        Assert.False(loader.TryLoad(Context(wrongExtension), out _, out error));
        Assert.Contains("invalid audio", error);
        Assert.False(loader.TryLoad(Context(Path.Combine(temp.Root, "missing.wma")), out _, out error));
        Assert.Null(factory.LastPath);
    }

    [Fact]
    public void Mp3Id3HeaderIsAccepted()
    {
        using var temp = new TempDirectory();
        var file = WriteAudio(temp, "music.mp3", new byte[] { (byte)'I', (byte)'D', (byte)'3' });
        var factory = new FakeSongFactory();
        var loader = new SongReplacementLoader(factory, new FakeSongPlayback());

        Assert.True(loader.TryLoad(Context(file), out _, out var error), error);
    }

    [Fact]
    public void Mp3FrameHeaderIsAccepted()
    {
        using var temp = new TempDirectory();
        var file = WriteAudio(temp, "music.mp3", new byte[] { 0xFF, 0xFB, 0x90, 0x64 });
        var factory = new FakeSongFactory();
        var loader = new SongReplacementLoader(factory, new FakeSongPlayback());

        Assert.True(loader.TryLoad(Context(file), out _, out var error), error);
    }

    [Fact]
    public void FactoryFailureOrNullReturnsAnErrorWithoutAValue()
    {
        using var temp = new TempDirectory();
        var file = WriteAudio(temp, "narration.wma", AsfHeader);

        var throwing = new SongReplacementLoader(new FakeSongFactory { Throw = true }, new FakeSongPlayback());
        Assert.False(throwing.TryLoad(Context(file), out var value, out var error));
        Assert.Null(value);
        Assert.Contains("song load failed", error);

        var empty = new SongReplacementLoader(new FakeSongFactory { ReturnNull = true }, new FakeSongPlayback());
        Assert.False(empty.TryLoad(Context(file), out value, out error));
        Assert.Null(value);
        Assert.Contains("returned null", error);
    }

    [Fact]
    public void WrongAssetTypeIsRejected()
    {
        var loader = new SongReplacementLoader(new FakeSongFactory(), new FakeSongPlayback());
        var context = new AssetLoadContext(
            new object(),
            typeof(Microsoft.Xna.Framework.Graphics.Texture2D),
            "/tmp/a.wma",
            null,
            _ => { });

        Assert.False(loader.CanLoad(typeof(Microsoft.Xna.Framework.Graphics.Texture2D)));
        Assert.False(loader.TryLoad(context, out _, out var error));
        Assert.Contains("not Song", error);
    }

    [Fact]
    public void DisposalPolicyDefersWhileTheSongIsActive()
    {
        using var temp = new TempDirectory();
        var file = WriteAudio(temp, "narration.wma", AsfHeader);
        var playback = new FakeSongPlayback();
        var loader = new SongReplacementLoader(new FakeSongFactory(), playback);
        Assert.True(loader.TryLoad(Context(file), out var value, out var error), error);

        playback.IsPlaying = true;
        playback.ActiveSong = value;
        Assert.False(loader.DisposalPolicy.CanDispose(value));

        playback.IsPlaying = false;
        Assert.True(loader.DisposalPolicy.CanDispose(value));
    }
}

public sealed class ContentPatcherV2SessionTests
{
    private static AssetReplacementEntry Entry(string typeName = "Texture2D", string target = "gfx/a") =>
        new(target, typeName, "assets/a.png", "/tmp/a.png", new Dictionary<string, object>(), 0);

    private static AssetLoaderRegistry RegistryWith(FakeLoader loader)
    {
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(loader, out var error), error);
        return registry;
    }

    private static V2ServeStatus Serve<T>(
        V2ReplacementSession session,
        AssetReplacementEntry entry,
        IAssetLoaderRegistry registry,
        out T value,
        out object conflict)
    {
        return session.TryServe(
            entry.Target,
            entry,
            registry,
            new object(),
            _ => { },
            _ => { },
            _ => { },
            out value,
            out conflict);
    }

    [Fact]
    public void ServesNewThenCached()
    {
        var session = new V2ReplacementSession();
        var registry = RegistryWith(new FakeLoader("Texture2D", typeof(string)) { Value = "asset" });

        Assert.Equal(
            V2ServeStatus.ServedNew,
            Serve(session, Entry(), registry, out string first, out _));
        Assert.Equal("asset", first);
        Assert.Equal(1, session.CacheCount);

        Assert.Equal(
            V2ServeStatus.ServedCached,
            Serve(session, Entry(), registry, out string second, out _));
        Assert.Same(first, second);
    }

    [Fact]
    public void TypeConflictDoesNotBuildASecondObject()
    {
        var session = new V2ReplacementSession();
        var registry = RegistryWith(new FakeLoader("Texture2D", typeof(string)) { Value = "asset" });

        Serve(session, Entry(), registry, out string _, out _);
        var status = Serve(session, Entry(), registry, out int _, out var conflict);

        Assert.Equal(V2ServeStatus.TypeConflict, status);
        Assert.Equal("asset", conflict);
    }

    [Fact]
    public void LoaderFailureAndMissingLoaderFallBack()
    {
        var session = new V2ReplacementSession();
        var failing = RegistryWith(new FakeLoader("Texture2D", typeof(string)) { Value = null });
        Assert.Equal(
            V2ServeStatus.NotUsable,
            Serve(session, Entry(), failing, out string _, out _));
        Assert.Equal(0, session.CacheCount);

        var empty = new AssetLoaderRegistry();
        Assert.Equal(
            V2ServeStatus.NotUsable,
            Serve(session, Entry(), empty, out string _, out _));
    }

    [Fact]
    public void LoaderTypeMismatchFallsBack()
    {
        var session = new V2ReplacementSession();
        var registry = RegistryWith(new FakeLoader("Texture2D", typeof(string)) { Value = "asset" });

        Assert.Equal(
            V2ServeStatus.NotUsable,
            Serve(session, Entry(), registry, out Guid _, out _));
        Assert.Equal(0, session.CacheCount);
    }

    [Fact]
    public void OwnedReplacementIsDisposedExactlyOnceOnUnload()
    {
        var session = new V2ReplacementSession();
        var asset = new FakeDisposable();
        var loader = new FakeLoader("Texture2D", typeof(FakeDisposable)) { Value = asset };
        var registry = RegistryWith(loader);

        Assert.Equal(
            V2ServeStatus.ServedNew,
            Serve(session, Entry(), registry, out FakeDisposable value, out _));
        Assert.Same(asset, value);
        Assert.Equal(1, session.OwnedCount);

        session.Unload(_ => { }, _ => { });

        Assert.Equal(1, asset.DisposeCount);
        Assert.Equal(0, session.OwnedCount);
        Assert.Equal(0, session.CacheCount);
    }

    [Fact]
    public void DisposalPolicyDefersThenReleasesOnALaterUnload()
    {
        var session = new V2ReplacementSession();
        var asset = new FakeDisposable();
        var policy = new FakeDisposalPolicy();
        var loader = new FakeLoader("Song", typeof(FakeDisposable))
        {
            Value = asset,
            DisposalPolicy = policy
        };
        var registry = RegistryWith(loader);

        Serve(session, Entry("Song"), registry, out FakeDisposable _, out _);

        policy.CanDisposeValue = false;
        session.Unload(_ => { }, _ => { });
        Assert.Equal(0, asset.DisposeCount);
        Assert.Equal(1, session.DeferredCount);

        policy.CanDisposeValue = true;
        session.Unload(_ => { }, _ => { });
        Assert.Equal(1, asset.DisposeCount);
        Assert.Equal(0, session.DeferredCount);
    }

    [Fact]
    public void ThrowingDisposalPolicyKeepsTheReplacementAlive()
    {
        var session = new V2ReplacementSession();
        var asset = new FakeDisposable();
        var loader = new FakeLoader("Song", typeof(FakeDisposable))
        {
            Value = asset,
            DisposalPolicy = new FakeDisposalPolicy { Throw = true }
        };
        var registry = RegistryWith(loader);
        var errors = new List<string>();

        Serve(session, Entry("Song"), registry, out FakeDisposable _, out _);
        session.Unload(_ => { }, ex => errors.Add(ex.Message));

        Assert.Equal(0, asset.DisposeCount);
        Assert.Equal(1, session.DeferredCount);
        Assert.Single(errors);
    }
}

public sealed class ContentPatcherV2MixedManifestTests
{
    [Fact]
    public void Texture2DAndSongShareOneV2Manifest()
    {
        using var temp = new TempDirectory();
        var root = Path.Combine(temp.Root, "patches");
        Directory.CreateDirectory(Path.Combine(root, "assets"));
        File.WriteAllBytes(Path.Combine(root, "assets", "main_menu.png"), new byte[] { 1, 2, 3 });
        var audio = new byte[24];
        new byte[]
        {
            0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11,
            0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C
        }.CopyTo(audio, 0);
        File.WriteAllBytes(Path.Combine(root, "assets", "narration.wma"), audio);

        var factory = new FakeSongFactory();
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(
            new Texture2DReplacementLoader(_ => new Microsoft.Xna.Framework.Graphics.Texture2D()), out var error), error);
        Assert.True(registry.TryRegister(
            new SongReplacementLoader(factory, new FakeSongPlayback()), out error), error);

        const string json = """
        {
          "manifestVersion": 2,
          "mod": { "id": "asher.mixed", "name": "Mixed", "version": "1.0.0" },
          "changes": [
            { "action": "Load", "target": "gfx/ui/main_menu", "type": "Texture2D", "fromFile": "assets/main_menu.png" },
            { "action": "Load", "target": "voice/Narration/narration_000", "type": "Song",
              "fromFile": "assets/narration.wma", "metadata": { "durationMilliseconds": 45000 } }
          ]
        }
        """;

        var result = AssetManifestParser.Parse(json, root, registry);

        Assert.False(result.HasErrors);
        Assert.Equal(2, result.Entries.Count);
        Assert.True(registry.TryValidateTypeNames(
            result.Entries.Select(e => e.TypeName), out var validationErrors));
        Assert.Empty(validationErrors);

        var session = new V2ReplacementSession();
        var texture = result.Entries.Single(e => e.TypeName == "Texture2D");
        var song = result.Entries.Single(e => e.TypeName == "Song");

        Assert.Equal(
            V2ServeStatus.ServedNew,
            session.TryServe(
                texture.Target, texture, registry, new object(),
                _ => { }, _ => { }, _ => { },
                out Microsoft.Xna.Framework.Graphics.Texture2D textureValue, out _));
        Assert.NotNull(textureValue);

        Assert.Equal(
            V2ServeStatus.ServedNew,
            session.TryServe(
                song.Target, song, registry, new object(),
                _ => { }, _ => { }, _ => { },
                out Microsoft.Xna.Framework.Media.Song songValue, out _));
        Assert.NotNull(songValue);
        Assert.Equal(TimeSpan.FromMilliseconds(45000), factory.LastDuration);

        Assert.Equal(2, session.CacheCount);
        Assert.Equal(2, session.OwnedCount);

        session.Unload(_ => { }, _ => { });
        Assert.Equal(1, ((Microsoft.Xna.Framework.Graphics.Texture2D)textureValue).DisposeCount);
        Assert.Equal(1, songValue.DisposeCount);
        Assert.Equal(0, session.CacheCount);
    }

    [Fact]
    public void AmbiguousLoadersAreReportedBeforeAnyLoad()
    {
        var registry = new AssetLoaderRegistry();
        registry.TryRegister(new FakeLoader("A", typeof(string)), out _);
        registry.TryRegister(new FakeLoader("B", typeof(string)), out _);

        Assert.False(registry.TryValidateTypeNames(new[] { "A" }, out var errors));
        Assert.Contains(errors, e => e.Contains("ambiguous") && e.Contains("'A'") && e.Contains("'B'"));

        Assert.False(registry.TryValidateTypeNames(new[] { "Missing" }, out errors));
        Assert.Contains(errors, e => e.Contains("no loader registered"));
    }
}

internal sealed class FakeSongFactory : ISongAssetFactory
{
    public bool Throw { get; set; }
    public bool ReturnNull { get; set; }
    public string? LastPath { get; private set; }
    public TimeSpan LastDuration { get; private set; }

    public object Create(string path, TimeSpan duration)
    {
        LastPath = path;
        LastDuration = duration;
        if (Throw) throw new InvalidOperationException("boom");
        return ReturnNull ? null! : new Microsoft.Xna.Framework.Media.Song();
    }
}

internal sealed class FakeSongPlayback : ISongPlayback
{
    public bool IsPlaying { get; set; }
    public object? ActiveSong { get; set; }

    public bool IsActive(object song) => ReferenceEquals(ActiveSong, song);
}

internal sealed class FakeDisposalPolicy : IReplacementDisposalPolicy
{
    public bool CanDisposeValue { get; set; } = true;
    public bool Throw { get; set; }

    public bool CanDispose(object instance) =>
        Throw ? throw new InvalidOperationException("policy failed") : CanDisposeValue;
}

internal sealed class FakeDisposable : IDisposable
{
    public int DisposeCount { get; private set; }
    public void Dispose() => DisposeCount++;
}
