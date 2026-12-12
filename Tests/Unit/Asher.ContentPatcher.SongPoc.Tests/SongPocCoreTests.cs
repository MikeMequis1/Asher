using System;
using System.Collections.Generic;
using System.IO;
using Asher.ContentPatcher.SongPoc;
using Xunit;

namespace Asher.ContentPatcher.SongPoc.Tests;

public sealed class SongPocCoreTests
{
    private sealed class TempFolder : IDisposable
    {
        public TempFolder()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "asher-song-poc-" + Guid.NewGuid().ToString("N"));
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

    private sealed class FakeMetadata : ISongMetadata
    {
        public FakeMetadata(string name = "narration_000", TimeSpan? duration = null)
        {
            Name = name;
            Duration = duration ?? TimeSpan.FromSeconds(42);
        }

        public string Name { get; }
        public TimeSpan Duration { get; }
    }

    private sealed class FakeHandle : ISongHandle
    {
        public FakeHandle(object value, ISongMetadata metadata)
        {
            Value = value;
            Metadata = metadata;
        }

        public object Value { get; }
        public ISongMetadata Metadata { get; }
        public int DisposeCount { get; private set; }

        public void Dispose() => DisposeCount++;
    }

    private sealed class FakeFactory : ISongFactory
    {
        public int Calls { get; private set; }
        public bool Throw { get; set; }
        public Exception? Error { get; set; }
        public Func<string, ISongHandle>? Factory { get; set; }

        public ISongHandle Create(string path)
        {
            Calls++;
            if (Error != null)
                throw Error;
            if (Throw)
                throw new InvalidOperationException("simulated song failure");
            return Factory!(path);
        }
    }

    private sealed class FakePlayback : ISongPlayback
    {
        public object? ActiveSong { get; set; }
        public bool IsPlaying { get; set; }

        public bool IsActive(object song) => ReferenceEquals(ActiveSong, song);
    }

    private static SongReplacementPlan Plan(
        TempFolder temp,
        string target = "voice/Narration/narration_000",
        string type = "Song",
        string file = "assets/custom-music.wma")
    {
        temp.Write(file, new byte[] { 1, 2, 3, 4 });
        var entry = new SongReplacementEntry(target, type, file);
        Assert.True(
            SongReplacementPlanner.TryCreate(temp.Path, entry, out var plan, out var error),
            error);
        return plan!;
    }

    private static FakeHandle Handle(
        string name = "narration_000",
        TimeSpan? duration = null) =>
        new FakeHandle(new object(), new FakeMetadata(name, duration));

    [Fact]
    public void Texture2D_is_the_v1_default_when_type_is_missing()
    {
        using var temp = new TempFolder();
        temp.Write("assets/tex.png", new byte[] { 1 });
        var entry = new SongReplacementEntry("gfx/ui/main_menu", null, "assets/tex.png");

        Assert.True(SongReplacementPlanner.TryCreate(temp.Path, entry, out var plan, out var error), error);
        Assert.NotNull(plan);
        Assert.Equal(SongReplacementType.Texture2D, plan!.Type);
    }

    [Fact]
    public void Song_narration_resolves()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);

        Assert.Equal("voice/Narration/narration_000", plan.Target);
        Assert.Equal(SongReplacementType.Song, plan.Type);
    }

    [Fact]
    public void Matcher_selects_exact_target_only()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);

        Assert.True(SongTargetMatcher.IsMatch(plan, "voice/Narration/narration_000"));
        Assert.True(SongTargetMatcher.IsMatch(plan, "Content\\voice\\Narration\\narration_000.xnb"));
        Assert.True(SongTargetMatcher.IsMatch(plan, "VOICE/NARRATION/NARRATION_000"));
        Assert.False(SongTargetMatcher.IsMatch(plan, "voice/endcredits"));
        Assert.False(SongTargetMatcher.IsMatch(plan, "voice/Narration/narration_050"));
        Assert.False(SongTargetMatcher.IsMatch(plan, "voice/Narration/narration_0000"));
        Assert.False(SongTargetMatcher.IsMatch(null, "voice/Narration/narration_000"));
        Assert.False(SongTargetMatcher.IsMatch(plan, null));
    }

    [Fact]
    public void Matcher_rejects_disabled_plan()
    {
        using var temp = new TempFolder();
        temp.Write("assets/custom-music.wma", new byte[] { 1 });
        var entry = new SongReplacementEntry(
            "voice/Narration/narration_000",
            "Song",
            "assets/custom-music.wma",
            enabled: false);

        Assert.True(SongReplacementPlanner.TryCreate(temp.Path, entry, out var plan, out var error), error);
        Assert.False(SongTargetMatcher.IsMatch(plan, "voice/Narration/narration_000"));
    }

    [Fact]
    public void Audio_signature_accepts_wma_and_mp3()
    {
        using var temp = new TempFolder();
        var wma = temp.Write(
            "assets/valid.wma",
            new byte[]
            {
                0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11,
                0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C,
                0x00, 0x00
            });
        var mp3Id3 = temp.Write(
            "assets/valid-id3.mp3",
            new byte[] { (byte)'I', (byte)'D', (byte)'3', 4, 0, 0, 0, 0, 0, 0 });
        var mp3Frame = temp.Write(
            "assets/valid-frame.mp3",
            new byte[] { 0xFF, 0xFB, 0x90, 0x64 });

        Assert.True(SongAudioSignature.IsSupported(wma));
        Assert.True(SongAudioSignature.IsSupported(mp3Id3));
        Assert.True(SongAudioSignature.IsSupported(mp3Frame));
    }

    [Fact]
    public void Audio_signature_rejects_invalid_or_missing()
    {
        using var temp = new TempFolder();
        var invalid = temp.Write("assets/invalid.wma", new byte[] { 1, 2, 3, 4 });
        var wav = temp.Write("assets/valid.wav", new byte[] { 0x52, 0x49, 0x46, 0x46 });

        Assert.False(SongAudioSignature.IsSupported(invalid));
        Assert.False(SongAudioSignature.IsSupported(Path.Combine(temp.Path, "missing.wma")));
        Assert.False(SongAudioSignature.IsSupported(wav));
        Assert.False(SongAudioSignature.IsSupported(null));
    }

    [Fact]
    public void Song_catalog_excludes_endcredits_and_abadis_forest()
    {
        Assert.True(SongTargetCatalog.IsSupported("voice/Narration/narration_000"));
        Assert.False(SongTargetCatalog.IsSupported("voice/endcredits"));
        Assert.False(SongTargetCatalog.IsSupported("voice/forest"));
    }

    [Fact]
    public void Abadis_forest_is_not_a_song_target()
    {
        using var temp = new TempFolder();
        temp.Write("assets/custom-music.wma", new byte[] { 1 });
        var entry = new SongReplacementEntry("voice/forest", "Song", "assets/custom-music.wma");

        Assert.False(SongReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("unsupported", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void M4A_is_rejected_for_the_song_contract()
    {
        using var temp = new TempFolder();
        temp.Write("assets/custom-music.m4a", new byte[] { 1 });
        var entry = new SongReplacementEntry("voice/Narration/narration_000", "Song", "assets/custom-music.m4a");

        Assert.False(SongReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("wma", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Custom_user_path_is_accepted_without_touching_the_original()
    {
        using var temp = new TempFolder();
        temp.Write("assets/my-custom-track.wma", new byte[] { 9, 8, 7 });
        var entry = new SongReplacementEntry(
            "voice/Narration/narration_000",
            "Song",
            "assets/my-custom-track.wma");

        Assert.True(SongReplacementPlanner.TryCreate(temp.Path, entry, out var plan, out var error), error);
        Assert.NotNull(plan);
        Assert.EndsWith("my-custom-track.wma", plan!.FullPath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new byte[] { 9, 8, 7 }, File.ReadAllBytes(plan.FullPath));
    }

    [Fact]
    public void Song_requires_audio_extension()
    {
        using var temp = new TempFolder();
        temp.Write("assets/custom-music.png", new byte[] { 1 });
        var entry = new SongReplacementEntry("voice/Narration/narration_000", "Song", "assets/custom-music.png");

        Assert.False(SongReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("wma", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Song_rejects_unknown_target()
    {
        using var temp = new TempFolder();
        temp.Write("assets/custom-music.wma", new byte[] { 1 });
        var entry = new SongReplacementEntry("voice/unknown", "Song", "assets/custom-music.wma");

        Assert.False(SongReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("unsupported", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Path_traversal_is_rejected()
    {
        using var temp = new TempFolder();
        var entry = new SongReplacementEntry("voice/Narration/narration_000", "Song", "../escape.wma");

        Assert.False(SongReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("escapes", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Absolute_path_is_rejected()
    {
        using var temp = new TempFolder();
        var entry = new SongReplacementEntry(
            "voice/Narration/narration_000",
            "Song",
            System.IO.Path.Combine(temp.Path, "assets/custom-music.wma"));

        Assert.False(SongReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("relative", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Missing_file_is_rejected()
    {
        using var temp = new TempFolder();
        var entry = new SongReplacementEntry("voice/Narration/narration_000", "Song", "assets/missing.wma");

        Assert.False(SongReplacementPlanner.TryCreate(temp.Path, entry, out _, out var error));
        Assert.Contains("not found", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Target_normalization_strips_content_and_xnb()
    {
        Assert.Equal("voice/Narration/narration_000", SongReplacementPlanner.NormalizeTarget("Content\\voice\\Narration\\narration_000.xnb"));
        Assert.Equal("voice/Narration/narration_000", SongReplacementPlanner.NormalizeTarget("/voice/Narration/narration_000"));
    }

    [Fact]
    public void Contract_accepts_valid_song()
    {
        Assert.True(SongContractValidator.Validate(new FakeMetadata()).IsValid);
    }

    [Fact]
    public void Contract_rejects_zero_duration_and_empty_name()
    {
        Assert.False(SongContractValidator.Validate(
            new FakeMetadata(duration: TimeSpan.Zero)).IsValid);
        Assert.False(SongContractValidator.Validate(
            new FakeMetadata(name: string.Empty)).IsValid);
        Assert.False(SongContractValidator.Validate(null).IsValid);
    }

    [Fact]
    public void Session_serves_new_and_reuses_cache()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var handle = Handle();
        var factory = new FakeFactory { Factory = _ => handle };
        var session = new SongReplacementSession();

        var first = session.TryServe(plan, factory, out var firstValue);
        var second = session.TryServe(plan, factory, out var secondValue);

        Assert.Equal(SongServeStatus.ServedNew, first.Status);
        Assert.Equal(SongServeStatus.ServedCached, second.Status);
        Assert.Same(firstValue, secondValue);
        Assert.Equal(1, factory.Calls);
        Assert.Equal(1, session.Count);
    }

    [Fact]
    public void Session_invalid_contract_disposes_and_does_not_cache()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var handle = Handle(duration: TimeSpan.Zero);
        var factory = new FakeFactory { Factory = _ => handle };
        var session = new SongReplacementSession();

        var result = session.TryServe(plan, factory, out _);

        Assert.Equal(SongServeStatus.Invalid, result.Status);
        Assert.Equal(1, handle.DisposeCount);
        Assert.Equal(0, session.Count);
    }

    [Fact]
    public void Session_factory_exception_falls_back()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var factory = new FakeFactory { Throw = true };
        var session = new SongReplacementSession();

        var result = session.TryServe(plan, factory, out _);

        Assert.Equal(SongServeStatus.Failed, result.Status);
        Assert.Contains("simulated", result.Error);
        Assert.Equal(0, session.Count);
    }

    [Fact]
    public void Session_media_player_initialization_failure_falls_back()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var factory = new FakeFactory
        {
            Error = new InvalidOperationException("MediaPlayer initialization failed")
        };
        var session = new SongReplacementSession();

        var result = session.TryServe(plan, factory, out _);

        Assert.Equal(SongServeStatus.Failed, result.Status);
        Assert.Contains("MediaPlayer", result.Error);
        Assert.Equal(0, session.Count);
    }

    [Fact]
    public void Session_defers_dispose_while_song_is_active()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var handle = Handle();
        var factory = new FakeFactory { Factory = _ => handle };
        var session = new SongReplacementSession();
        Assert.True(session.TryServe(plan, factory, out var value).Served);
        var playback = new FakePlayback { ActiveSong = value, IsPlaying = true };

        session.Unload(playback: playback);
        Assert.Equal(0, handle.DisposeCount);
        Assert.Equal(1, session.Count);

        playback.IsPlaying = false;
        session.Unload(playback: playback);
        Assert.Equal(1, handle.DisposeCount);
        Assert.Equal(0, session.Count);
    }

    [Fact]
    public void Session_disposes_when_not_active_or_without_playback()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var handle = Handle();
        var factory = new FakeFactory { Factory = _ => handle };
        var session = new SongReplacementSession();
        Assert.True(session.TryServe(plan, factory, out var value).Served);
        var playback = new FakePlayback { ActiveSong = new object(), IsPlaying = true };

        session.Unload(playback: playback);
        Assert.Equal(1, handle.DisposeCount);
        Assert.Equal(0, session.Count);
    }

    [Fact]
    public void Session_force_dispose_releases_active_song()
    {
        using var temp = new TempFolder();
        var plan = Plan(temp);
        var handle = Handle();
        var factory = new FakeFactory { Factory = _ => handle };
        var session = new SongReplacementSession();
        Assert.True(session.TryServe(plan, factory, out _).Served);

        session.Dispose();
        session.Dispose();

        Assert.Equal(1, handle.DisposeCount);
        Assert.Equal(0, session.Count);
    }

    [Fact]
    public void Session_does_not_serve_texture2d_or_disabled_plans()
    {
        using var temp = new TempFolder();
        temp.Write("assets/tex.png", new byte[] { 1 });
        var texEntry = new SongReplacementEntry("gfx/ui/main_menu", null, "assets/tex.png");
        Assert.True(SongReplacementPlanner.TryCreate(temp.Path, texEntry, out var texPlan, out var texError), texError);
        var factory = new FakeFactory { Factory = _ => Handle() };
        var session = new SongReplacementSession();

        Assert.Equal(SongServeStatus.Failed, session.TryServe(texPlan, factory, out _).Status);

        temp.Write("assets/custom-music.wma", new byte[] { 1 });
        var disabledEntry = new SongReplacementEntry("voice/Narration/narration_000", "Song", "assets/custom-music.wma", enabled: false);
        Assert.True(SongReplacementPlanner.TryCreate(temp.Path, disabledEntry, out var disabledPlan, out var disabledError), disabledError);
        Assert.Equal(SongServeStatus.Failed, session.TryServe(disabledPlan, factory, out _).Status);
        Assert.Equal(0, factory.Calls);
    }
}


