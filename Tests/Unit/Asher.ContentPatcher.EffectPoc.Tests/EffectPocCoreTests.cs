using System;
using System.Collections.Generic;
using System.IO;
using Asher.ContentPatcher.EffectPoc;
using Xunit;

namespace Asher.ContentPatcher.EffectPoc.Tests;

public sealed class EffectPocCoreTests
{
    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "asher-effect-poc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; }

        public string Write(string relative, byte[] bytes)
        {
            var fullPath = System.IO.Path.Combine(Path, relative);
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(fullPath)!);
            File.WriteAllBytes(fullPath, bytes);
            return fullPath;
        }

        public void Dispose()
        {
            try { Directory.Delete(Path, true); } catch { }
        }
    }

    private sealed class FakeMetadata : IEffectMetadata
    {
        public FakeMetadata(IEnumerable<string> names, int techniques = 1, int passes = 1)
        {
            ParameterNames = new List<string>(names);
            TechniqueCount = techniques;
            CurrentTechniquePassCount = passes;
        }

        public IReadOnlyCollection<string> ParameterNames { get; }
        public int TechniqueCount { get; }
        public int CurrentTechniquePassCount { get; }
    }

    private sealed class FakeHandle : IEffectHandle
    {
        public FakeHandle(object value, IEffectMetadata metadata)
        {
            Value = value;
            Metadata = metadata;
        }

        public object Value { get; }
        public IEffectMetadata Metadata { get; }
        public int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }

    private sealed class FakeFactory : IEffectFactory
    {
        public int Calls { get; private set; }
        public bool Throw { get; set; }
        public Func<byte[], IEffectHandle>? Factory { get; set; }

        public IEffectHandle Create(byte[] bytes)
        {
            Calls++;
            if (Throw)
                throw new InvalidOperationException("simulated load failure");
            return Factory!(bytes);
        }
    }

    private static EffectReplacementPlan Plan(
        TempFolder temp,
        string target = "shaders/filter",
        string type = "Effect",
        string file = "assets/filter.fxo")
    {
        temp.Write(file, new byte[] { 1, 2, 3, 4 });
        var entry = new EffectReplacementEntry(target, type, file);
        Assert.True(
            EffectReplacementPlanner.TryCreate(temp.Path, entry, out var plan, out var error),
            error);
        return plan!;
    }

    private static FakeHandle Handle(params string[] parameters) =>
        new FakeHandle(new object(), new FakeMetadata(parameters));

    [Fact]
    public void Texture2D_is_the_v1_default_when_type_is_missing()
    {
        using var temp = new TempFolder();
        temp.Write("assets/tex.png", new byte[] { 1 });
        var entry = new EffectReplacementEntry("gfx/ui/main_menu", null, "assets/tex.png");

        Assert.True(EffectReplacementPlanner.TryCreate(temp.Path, entry, out var plan, out var error), error);
        Assert.NotNull(plan);
        Assert.Equal(ReplacementType.Texture2D, plan!.Type);
        Assert.Null(plan.Contract);
    }

    [Fact]
    public void Effect_filter_resolves_its_contract()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);

        Assert.Equal("shaders/filter", plan.Target);
        Assert.Equal(ReplacementType.Effect, plan.Type);
        Assert.NotNull(plan.Contract);
        Assert.Contains("burn", plan.Contract!.RequiredParameters);
        Assert.Contains("saturation", plan.Contract.RequiredParameters);
        Assert.Contains("brite", plan.Contract.RequiredParameters);
    }

    [Fact]
    public void Effect_requires_fxo()
    {
        using var temp = new TempFolder();
        temp.Write("assets/filter.png", new byte[] { 1 });
        var entry = new EffectReplacementEntry("shaders/filter", "Effect", "assets/filter.png");

        Assert.False(EffectReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("fxo", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Effect_rejects_unknown_target()
    {
        using var temp = new TempFolder();
        temp.Write("assets/filter.fxo", new byte[] { 1 });
        var entry = new EffectReplacementEntry("shaders/unknown", "Effect", "assets/filter.fxo");

        Assert.False(EffectReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("unknown", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Path_traversal_is_rejected()
    {
        using var temp = new TempFolder();
        var entry = new EffectReplacementEntry("shaders/filter", "Effect", "../escape.fxo");

        Assert.False(EffectReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("escapes", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Absolute_path_is_rejected()
    {
        using var temp = new TempFolder();
        var entry = new EffectReplacementEntry(
            "shaders/filter",
            "Effect",
            System.IO.Path.Combine(temp.Path, "assets/filter.fxo"));

        Assert.False(EffectReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("relative", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Missing_file_is_rejected()
    {
        using var temp = new TempFolder();
        var entry = new EffectReplacementEntry("shaders/filter", "Effect", "assets/missing.fxo");

        Assert.False(EffectReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("not found", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Target_normalization_strips_content_and_xnb()
    {
        Assert.Equal("shaders/filter", EffectReplacementPlanner.NormalizeTarget("Content\\shaders\\filter.xnb"));
        Assert.Equal("shaders/filter", EffectReplacementPlanner.NormalizeTarget("/shaders/filter"));
    }

    [Fact]
    public void Contract_accepts_all_required_parameters()
    {
        var contract = EffectTargetContract.For("shaders/filter")!;
        var metadata = new FakeMetadata(new[] { "burn", "saturation", "r", "g", "b", "brite", "TextureSampler" });

        Assert.True(EffectContractValidator.Validate(contract, metadata).IsValid);
    }

    [Fact]
    public void Contract_rejects_missing_parameter()
    {
        var contract = EffectTargetContract.For("shaders/filter")!;
        var metadata = new FakeMetadata(new[] { "burn", "saturation", "r", "g", "b" });

        var result = EffectContractValidator.Validate(contract, metadata);
        Assert.False(result.IsValid);
        Assert.Contains("brite", result.Error);
    }

    [Fact]
    public void Contract_rejects_no_technique_or_pass()
    {
        var contract = EffectTargetContract.For("shaders/filter")!;

        Assert.False(EffectContractValidator.Validate(
            contract,
            new FakeMetadata(new[] { "burn", "saturation", "r", "g", "b", "brite" }, techniques: 0)).IsValid);
        Assert.False(EffectContractValidator.Validate(
            contract,
            new FakeMetadata(new[] { "burn", "saturation", "r", "g", "b", "brite" }, passes: 0)).IsValid);
    }

    [Fact]
    public void Session_serves_new_and_reuses_cache()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var handle = Handle("burn", "saturation", "r", "g", "b", "brite");
        var factory = new FakeFactory { Factory = _ => handle };
        var session = new EffectReplacementSession();

        var first = session.TryServe(plan, () => File.ReadAllBytes(plan.FullPath), factory, out var firstValue);
        var second = session.TryServe(plan, () => throw new InvalidOperationException("must not read"), factory, out var secondValue);

        Assert.Equal(EffectServeStatus.ServedNew, first.Status);
        Assert.Equal(EffectServeStatus.ServedCached, second.Status);
        Assert.Same(firstValue, secondValue);
        Assert.Equal(1, factory.Calls);
        Assert.Equal(1, session.Count);
    }

    [Fact]
    public void Session_invalid_contract_disposes_and_does_not_cache()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var handle = Handle("burn", "saturation", "r", "g", "b");
        var factory = new FakeFactory { Factory = _ => handle };
        var session = new EffectReplacementSession();

        var result = session.TryServe(plan, () => File.ReadAllBytes(plan.FullPath), factory, out _);

        Assert.Equal(EffectServeStatus.Invalid, result.Status);
        Assert.Equal(1, handle.DisposeCount);
        Assert.Equal(0, session.Count);
    }

    [Fact]
    public void Session_factory_exception_falls_back()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var factory = new FakeFactory { Throw = true };
        var session = new EffectReplacementSession();

        var result = session.TryServe(plan, () => File.ReadAllBytes(plan.FullPath), factory, out _);

        Assert.Equal(EffectServeStatus.Failed, result.Status);
        Assert.Contains("simulated", result.Error);
        Assert.Equal(0, session.Count);
    }

    [Fact]
    public void Session_read_exception_falls_back()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var factory = new FakeFactory { Factory = _ => Handle("burn", "saturation", "r", "g", "b", "brite") };
        var session = new EffectReplacementSession();

        var result = session.TryServe(plan, () => throw new IOException("locked"), factory, out _);

        Assert.Equal(EffectServeStatus.Failed, result.Status);
        Assert.Contains("locked", result.Error);
        Assert.Equal(0, factory.Calls);
    }

    [Fact]
    public void Session_unload_disposes_once_and_is_idempotent()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var handle = Handle("burn", "saturation", "r", "g", "b", "brite");
        var factory = new FakeFactory { Factory = _ => handle };
        var session = new EffectReplacementSession();
        Assert.True(session.TryServe(plan, () => File.ReadAllBytes(plan.FullPath), factory, out _).Served);

        session.Unload();
        session.Unload();

        Assert.Equal(1, handle.DisposeCount);
        Assert.Equal(0, session.Count);
    }

    [Fact]
    public void Session_does_not_serve_texture2d_plan()
    {
        using var temp = new TempFolder();
        temp.Write("assets/tex.png", new byte[] { 1 });
        var entry = new EffectReplacementEntry("gfx/ui/main_menu", null, "assets/tex.png");
        Assert.True(EffectReplacementPlanner.TryCreate(temp.Path, entry, out var plan, out var error), error);
        var factory = new FakeFactory { Factory = _ => Handle("burn", "saturation", "r", "g", "b", "brite") };
        var session = new EffectReplacementSession();

        var result = session.TryServe(plan, () => File.ReadAllBytes(plan!.FullPath), factory, out _);

        Assert.Equal(EffectServeStatus.Failed, result.Status);
        Assert.Equal(0, factory.Calls);
    }

    [Fact]
    public void Disabled_plan_is_not_served()
    {
        using var temp = new TempFolder();
        temp.Write("assets/filter.fxo", new byte[] { 1 });
        var entry = new EffectReplacementEntry("shaders/filter", "Effect", "assets/filter.fxo", enabled: false);
        Assert.True(EffectReplacementPlanner.TryCreate(temp.Path, entry, out var plan, out var error), error);
        var factory = new FakeFactory { Factory = _ => Handle("burn", "saturation", "r", "g", "b", "brite") };
        var session = new EffectReplacementSession();

        var result = session.TryServe(plan, () => File.ReadAllBytes(plan!.FullPath), factory, out _);

        Assert.Equal(EffectServeStatus.Failed, result.Status);
        Assert.Equal(0, factory.Calls);
    }
}

