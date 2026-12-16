using Asher.Patching.ContentPatcher.V2;

namespace Asher.Services.Tests;

public sealed class ContentPatcherV2EffectLoaderTests
{
    private static readonly string[] FilterParameters =
    {
        "burn", "saturation", "r", "g", "b", "brite"
    };

    private static AssetLoadContext Context(
        string path,
        string target = "shaders/filter",
        IDictionary<string, object>? metadata = null) =>
        new(
            new object(),
            typeof(Microsoft.Xna.Framework.Graphics.Effect),
            path,
            (IReadOnlyDictionary<string, object>?)metadata,
            _ => { },
            target);

    private static string WriteFxo(TempDirectory temp, string name = "filter.fxo", int bytes = 8)
    {
        return EffectTestData.WriteContainer(temp, name, bytes);
    }

    [Fact]
    public void LoaderRegistersAndResolvesByNameAndClrType()
    {
        var loader = new EffectReplacementLoader(new FakeEffectFactory());
        var registry = new AssetLoaderRegistry();

        Assert.True(registry.TryRegister(loader, out var error), error);
        Assert.Same(loader, registry.ResolveByTypeName("effect"));
        Assert.Same(loader, registry.Resolve(typeof(Microsoft.Xna.Framework.Graphics.Effect)));
        Assert.Null(registry.Resolve(typeof(Microsoft.Xna.Framework.Graphics.Texture2D)));
        Assert.Equal("Effect", loader.TypeName);
        Assert.Equal(EffectReplacementLoader.XnaTypeFullName, loader.AssetTypeFullName);
        Assert.True(loader.OwnsInstance);
        Assert.Null(loader.DisposalPolicy);
    }

    [Fact]
    public void RawFxoIsRejectedByTheLoader()
    {
        using var temp = new TempDirectory();
        var file = EffectTestData.WriteRaw(temp);
        var factory = new FakeEffectFactory();
        var loader = new EffectReplacementLoader(factory);

        Assert.False(loader.TryLoad(Context(file), out _, out var error));
        Assert.Contains("container", error);
        Assert.Equal(0, factory.Calls);
    }

    [Fact]
    public void InvalidContainerHeaderIsRejectedByTheLoader()
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Root, "filter.fxo");
        var container = EffectTestData.Container();
        container[0] = 0;
        File.WriteAllBytes(file, container);
        var factory = new FakeEffectFactory();
        var loader = new EffectReplacementLoader(factory);

        Assert.False(loader.TryLoad(Context(file), out _, out var error));
        Assert.Contains("container", error);
        Assert.Equal(0, factory.Calls);
    }

    [Fact]
    public void ValidFxoAndContractMetadataAreServed()
    {
        using var temp = new TempDirectory();
        var file = WriteFxo(temp);
        var factory = new FakeEffectFactory();
        var loader = new EffectReplacementLoader(factory);

        Assert.True(loader.TryLoad(Context(file), out var value, out var error), error);
        Assert.IsType<Microsoft.Xna.Framework.Graphics.Effect>(value);
        Assert.Equal(1, factory.Calls);
        Assert.Equal(File.ReadAllBytes(file), factory.LastBytes);
    }

    [Theory]
    [InlineData(".fx")]
    [InlineData(".xnb")]
    [InlineData(".txt")]
    public void NonFxoExtensionsAreRejectedWithoutCallingTheFactory(string extension)
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Root, "filter" + extension);
        File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
        var factory = new FakeEffectFactory();
        var loader = new EffectReplacementLoader(factory);

        Assert.False(loader.TryLoad(Context(path), out _, out var error));
        Assert.Contains(".fxo", error);
        Assert.Equal(0, factory.Calls);
    }

    [Fact]
    public void MissingAndEmptyFilesAreRejected()
    {
        using var temp = new TempDirectory();
        var factory = new FakeEffectFactory();
        var loader = new EffectReplacementLoader(factory);

        Assert.False(loader.TryLoad(
            Context(Path.Combine(temp.Root, "missing.fxo")), out _, out var missingError));
        Assert.Contains("file not found", missingError);

        var empty = Path.Combine(temp.Root, "empty.fxo");
        File.WriteAllBytes(empty, Array.Empty<byte>());
        Assert.False(loader.TryLoad(Context(empty), out _, out var emptyError));
        Assert.Contains("empty", emptyError);

        Assert.Equal(0, factory.Calls);
    }

    [Fact]
    public void UnsupportedTargetIsRejected()
    {
        using var temp = new TempDirectory();
        var loader = new EffectReplacementLoader(new FakeEffectFactory());
        var file = WriteFxo(temp);

        Assert.False(loader.TryLoad(Context(file, "shaders/unknown"), out _, out var error));
        Assert.Contains("unsupported Effect target", error);
    }

    [Fact]
    public void TargetIsNormalizedBeforeContractLookup()
    {
        using var temp = new TempDirectory();
        var factory = new FakeEffectFactory();
        var loader = new EffectReplacementLoader(factory);
        var file = WriteFxo(temp);

        Assert.True(
            loader.TryLoad(Context(file, @"Content\shaders\filter.xnb"), out _, out var error),
            error);
        Assert.Equal(1, factory.Calls);
    }

    [Fact]
    public void FactoryFailureAndNullAreReported()
    {
        using var temp = new TempDirectory();
        var file = WriteFxo(temp);
        var throwing = new FakeEffectFactory { Throw = true };
        var loader = new EffectReplacementLoader(throwing);

        Assert.False(loader.TryLoad(Context(file), out var value, out var error));
        Assert.Null(value);
        Assert.Contains("effect load failed", error);

        var emptyFactory = new FakeEffectFactory { ReturnNull = true };
        var emptyLoader = new EffectReplacementLoader(emptyFactory);
        Assert.False(emptyLoader.TryLoad(Context(file), out value, out error));
        Assert.Null(value);
        Assert.Contains("returned null", error);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    public void CompiledMetadataWithoutTechniquesOrPassesIsRejected(int techniques, int passes)
    {
        using var temp = new TempDirectory();
        var file = WriteFxo(temp);
        var factory = new FakeEffectFactory
        {
            Metadata = new FakeEffectMetadata(FilterParameters, techniques, passes)
        };
        var loader = new EffectReplacementLoader(factory);

        Assert.False(loader.TryLoad(Context(file), out _, out var error));
        Assert.Contains("no ", error);
        Assert.Equal(1, factory.LastHandle!.DisposeCount);
    }

    [Fact]
    public void MissingRequiredParameterIsRejectedAndTheHandleIsDisposed()
    {
        using var temp = new TempDirectory();
        var file = WriteFxo(temp);
        var factory = new FakeEffectFactory
        {
            Metadata = new FakeEffectMetadata(FilterParameters.Take(5), 1, 1)
        };
        var loader = new EffectReplacementLoader(factory);

        Assert.False(loader.TryLoad(Context(file), out _, out var error));
        Assert.Contains("brite", error);
        Assert.Equal(1, factory.LastHandle!.DisposeCount);
    }

    [Fact]
    public void WrongAssetTypeIsRejected()
    {
        var loader = new EffectReplacementLoader(new FakeEffectFactory());
        var context = new AssetLoadContext(
            new object(),
            typeof(Microsoft.Xna.Framework.Graphics.Texture2D),
            "/tmp/filter.fxo",
            null,
            _ => { },
            "shaders/filter");

        Assert.False(loader.CanLoad(typeof(Microsoft.Xna.Framework.Graphics.Texture2D)));
        Assert.False(loader.TryLoad(context, out _, out var error));
        Assert.Contains("not Effect", error);
    }

    [Fact]
    public void AllKnownEffectTargetsResolveAContract()
    {
        foreach (var target in EffectTargetContract.KnownTargets)
        {
            var contract = EffectTargetContract.For(target);
            Assert.NotNull(contract);
            Assert.Equal(target, contract!.Target);
            Assert.NotEmpty(contract.RequiredParameters);
        }
    }

    [Fact]
    public void DuplicateEffectLoaderRegistrationIsRejected()
    {
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(new EffectReplacementLoader(new FakeEffectFactory()), out _));

        Assert.False(registry.TryRegister(
            new FakeLoader("Effect", typeof(Microsoft.Xna.Framework.Graphics.Effect)), out var error));
        Assert.Contains("already registered", error);
    }
}

public sealed class ContentPatcherV2EffectSessionTests
{
    private static AssetReplacementEntry Entry(string target = "shaders/filter", string type = "Effect") =>
        new(target, type, "assets/filter.fxo", "/tmp/filter.fxo", new Dictionary<string, object>(), 0);

    private static V2ServeStatus Serve<T>(
        V2ReplacementSession session,
        AssetReplacementEntry entry,
        AssetLoaderRegistry registry,
        out T value,
        out object conflict) =>
        session.TryServe(
            entry.Target, entry, registry, new object(),
            _ => { }, _ => { }, _ => { }, out value, out conflict);

    [Fact]
    public void EffectIsCachedOwnedAndDisposedOnUnload()
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Root, "filter.fxo");
        File.WriteAllBytes(file, EffectTestData.Container());

        var effect = new Microsoft.Xna.Framework.Graphics.Effect();
        var factory = new FakeEffectFactory { Value = effect };
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(new EffectReplacementLoader(factory), out var error), error);

        var entry = new AssetReplacementEntry(
            "shaders/filter", "Effect", "assets/filter.fxo", file, new Dictionary<string, object>(), 0);
        var session = new V2ReplacementSession();

        Assert.Equal(
            V2ServeStatus.ServedNew,
            Serve(session, entry, registry, out Microsoft.Xna.Framework.Graphics.Effect first, out _));
        Assert.Same(effect, first);
        Assert.Equal(1, session.CacheCount);
        Assert.Equal(1, session.OwnedCount);
        Assert.Equal(1, factory.Calls);

        Assert.Equal(
            V2ServeStatus.ServedCached,
            Serve(session, entry, registry, out Microsoft.Xna.Framework.Graphics.Effect second, out _));
        Assert.Same(first, second);
        Assert.Equal(1, factory.Calls);

        session.Unload(_ => { }, _ => { });
        Assert.Equal(1, effect.DisposeCount);
        Assert.Equal(0, session.CacheCount);
        Assert.Equal(0, session.OwnedCount);
    }

    [Fact]
    public void InvalidEffectFallsBackAndIsNotCached()
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Root, "filter.fxo");
        File.WriteAllBytes(file, EffectTestData.Container());

        var factory = new FakeEffectFactory
        {
            Metadata = new FakeEffectMetadata(new[] { "burn" }, 1, 1)
        };
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(new EffectReplacementLoader(factory), out var error), error);

        var session = new V2ReplacementSession();
        var status = Serve(
            session,
            new AssetReplacementEntry(
                "shaders/filter", "Effect", "assets/filter.fxo", file, new Dictionary<string, object>(), 0),
            registry,
            out Microsoft.Xna.Framework.Graphics.Effect value,
            out _);

        Assert.Equal(V2ServeStatus.NotUsable, status);
        Assert.Null(value);
        Assert.Equal(0, session.CacheCount);
        Assert.Equal(0, session.OwnedCount);
    }

    [Fact]
    public void TypeConflictIsReportedForTheSameTarget()
    {
        using var temp = new TempDirectory();
        var file = Path.Combine(temp.Root, "filter.fxo");
        File.WriteAllBytes(file, EffectTestData.Container());

        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(
            new EffectReplacementLoader(new FakeEffectFactory()), out var error), error);

        var session = new V2ReplacementSession();
        var entry = new AssetReplacementEntry(
            "shaders/filter", "Effect", "assets/filter.fxo", file, new Dictionary<string, object>(), 0);

        Serve(session, entry, registry, out Microsoft.Xna.Framework.Graphics.Effect _, out _);
        var status = Serve(
            session, entry, registry,
            out Microsoft.Xna.Framework.Graphics.Texture2D _, out var conflict);

        Assert.Equal(V2ServeStatus.TypeConflict, status);
        Assert.IsType<Microsoft.Xna.Framework.Graphics.Effect>(conflict);
    }

    [Fact]
    public void DisposalFailureDoesNotStopTheRemainingDisposals()
    {
        var registry = new AssetLoaderRegistry();
        var loader = new FakeLoader("Effect", typeof(Microsoft.Xna.Framework.Graphics.Effect));
        Assert.True(registry.TryRegister(loader, out var error), error);

        var throwing = new Microsoft.Xna.Framework.Graphics.Effect { ThrowOnDispose = true };
        var healthy = new Microsoft.Xna.Framework.Graphics.Effect();
        var session = new V2ReplacementSession();
        var errors = new List<string>();

        var first = new AssetReplacementEntry(
            "shaders/filter", "Effect", "a.fxo", "/tmp/a.fxo", new Dictionary<string, object>(), 0);
        var second = new AssetReplacementEntry(
            "shaders/bloom", "Effect", "b.fxo", "/tmp/b.fxo", new Dictionary<string, object>(), 1);

        loader.Value = throwing;
        Serve(session, first, registry, out Microsoft.Xna.Framework.Graphics.Effect _, out _);
        loader.Value = healthy;
        Serve(session, second, registry, out Microsoft.Xna.Framework.Graphics.Effect _, out _);

        session.Unload(_ => { }, ex => errors.Add(ex.Message));

        Assert.Single(errors);
        Assert.Equal(1, throwing.DisposeCount);
        Assert.Equal(1, healthy.DisposeCount);
        Assert.Equal(0, session.OwnedCount);
    }
}

public sealed class ContentPatcherV2ThreeTypeManifestTests
{
    [Fact]
    public void Texture2DSongAndEffectShareOneManifest()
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
        File.WriteAllBytes(Path.Combine(root, "assets", "filter.fxo"), EffectTestData.Container());

        var songFactory = new FakeSongFactory();
        var effectFactory = new FakeEffectFactory();
        var registry = new AssetLoaderRegistry();
        Assert.True(registry.TryRegister(
            new Texture2DReplacementLoader(_ => new Microsoft.Xna.Framework.Graphics.Texture2D()), out var error), error);
        Assert.True(registry.TryRegister(
            new SongReplacementLoader(songFactory, new FakeSongPlayback()), out error), error);
        Assert.True(registry.TryRegister(new EffectReplacementLoader(effectFactory), out error), error);

        const string json = """
        {
          "manifestVersion": 2,
          "changes": [
            { "action": "Load", "target": "gfx/ui/main_menu", "type": "Texture2D", "fromFile": "assets/main_menu.png" },
            { "action": "Load", "target": "voice/Narration/narration_000", "type": "Song",
              "fromFile": "assets/narration.wma", "metadata": { "durationMilliseconds": 45000 } },
            { "action": "Load", "target": "shaders/filter", "type": "Effect", "fromFile": "assets/filter.fxo" }
          ]
        }
        """;

        var result = AssetManifestParser.Parse(json, root, registry);

        Assert.False(result.HasErrors);
        Assert.Equal(3, result.Entries.Count);
        Assert.True(registry.TryValidateTypeNames(
            result.Entries.Select(e => e.TypeName), out var validationErrors));
        Assert.Empty(validationErrors);

        var session = new V2ReplacementSession();
        foreach (var entry in result.Entries)
        {
            if (entry.TypeName == "Texture2D")
            {
                Assert.Equal(
                    V2ServeStatus.ServedNew,
                    session.TryServe(
                        entry.Target, entry, registry, new object(),
                        _ => { }, _ => { }, _ => { },
                        out Microsoft.Xna.Framework.Graphics.Texture2D _, out _));
            }
            else if (entry.TypeName == "Song")
            {
                Assert.Equal(
                    V2ServeStatus.ServedNew,
                    session.TryServe(
                        entry.Target, entry, registry, new object(),
                        _ => { }, _ => { }, _ => { },
                        out Microsoft.Xna.Framework.Media.Song _, out _));
            }
            else
            {
                Assert.Equal(
                    V2ServeStatus.ServedNew,
                    session.TryServe(
                        entry.Target, entry, registry, new object(),
                        _ => { }, _ => { }, _ => { },
                        out Microsoft.Xna.Framework.Graphics.Effect _, out _));
            }
        }

        Assert.Equal(3, session.CacheCount);
        Assert.Equal(3, session.OwnedCount);
        Assert.Equal(1, effectFactory.Calls);

        session.Unload(_ => { }, _ => { });
        Assert.Equal(0, session.CacheCount);
        Assert.Equal(0, session.OwnedCount);
    }
}

internal sealed class FakeEffectMetadata : IEffectMetadata
{
    public FakeEffectMetadata(IEnumerable<string> names, int techniques = 1, int passes = 1)
    {
        ParameterNames = new List<string>(names);
        TechniqueCount = techniques;
        CurrentTechniquePassCount = passes;
        TechniqueNames = Enumerable.Range(0, Math.Max(0, techniques))
            .Select(i => i == 0 ? "Filter" : "Technique" + (i + 1))
            .ToList();
        TechniquePassCounts = Enumerable.Repeat(passes, Math.Max(0, techniques)).ToList();
    }

    public IReadOnlyCollection<string> ParameterNames { get; }
    public IReadOnlyList<string> TechniqueNames { get; }
    public IReadOnlyList<int> TechniquePassCounts { get; }
    public int TechniqueCount { get; }
    public int CurrentTechniquePassCount { get; }
}

internal sealed class FakeEffectHandle : IEffectAssetHandle
{
    public FakeEffectHandle(object value, IEffectMetadata metadata)
    {
        Value = value;
        Metadata = metadata;
    }

    public object Value { get; }
    public IEffectMetadata Metadata { get; }
    public int DisposeCount { get; private set; }

    public void Dispose() => DisposeCount++;
}

internal sealed class FakeEffectFactory : IEffectAssetFactory
{
    public int Calls { get; private set; }
    public bool Throw { get; set; }
    public bool ReturnNull { get; set; }
    public IEffectMetadata Metadata { get; set; } = new FakeEffectMetadata(
        new[] { "burn", "saturation", "r", "g", "b", "brite" });
    public object? Value { get; set; }
    public byte[]? LastBytes { get; private set; }
    public FakeEffectHandle? LastHandle { get; private set; }

    public IEffectAssetHandle Create(object contentManager, byte[] bytes)
    {
        Calls++;
        LastBytes = bytes;
        if (Throw)
            throw new InvalidOperationException("simulated load failure");
        if (ReturnNull)
            return null!;

        LastHandle = new FakeEffectHandle(
            Value ?? new Microsoft.Xna.Framework.Graphics.Effect(),
            Metadata);
        return LastHandle;
    }
}
