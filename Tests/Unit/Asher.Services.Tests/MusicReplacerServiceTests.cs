using Asher.Services.Implementations;
using Asher.Services.Interfaces;

namespace Asher.Services.Tests;

public sealed class MusicReplacerServiceTests
{
    private sealed class FakeLaunch : IGameLaunchService
    {
        public string? GameFolder { get; set; }
        public string? ResolveGameFolderPath() => GameFolder;
        public bool TryLaunchGame(out string? errorMessage) { errorMessage = null; return true; }
    }

    private static MusicReplacerService CreateService(FakeLaunch launch) =>
        new(launch, _ => new ModuleValidationResult { IsValid = true, State = "valid" });

    private static (TempDirectory Temp, FakeLaunch Launch, string Game, string Module) CreateInstall()
    {
        var temp = new TempDirectory();
        string game = temp.CreateGameFolder("game");
        string module = temp.CreateDirectory("game", "Asher", "Mods", "Asher.Patching.MusicReplacer");
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", "Asher.Patching.MusicReplacer.dll"), string.Empty);
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", "Asher.Patching.MusicReplacer", "FAudio.dll"), string.Empty);
        return (temp, new FakeLaunch { GameFolder = game }, game, module);
    }

    [Fact]
    public async Task StateNoConfigReportsNoConfigButModuleInstalled()
    {
        var (temp, launch, _, _) = CreateInstall();
        using (temp)
        {
            var service = CreateService(launch);
            var state = await service.GetStateAsync();
            Assert.True(state.ModuleInstalled);
            Assert.True(state.NativePresent);
            Assert.False(state.ConfigExists);
            Assert.Equal("no_config", state.ConfigurationState);
            Assert.Equal(20, state.Cues.Count);
            Assert.All(state.Cues, cue => Assert.False(cue.Configured));
        }
    }

    [Fact]
    public async Task ImportCopiesAssetAndPersistsConfig()
    {
        var (temp, launch, _, _) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);

            var result = await service.ImportAsync("forest", source);

            Assert.True(result.Success, result.ErrorMessage);
            string config = Path.Combine(temp.Root, "game", "Asher", "Mods", "Asher.Patching.MusicReplacer", "music-replacer.json");
            Assert.True(File.Exists(config));
            string asset = Path.Combine(temp.Root, "game", "Asher", "Mods", "Asher.Patching.MusicReplacer", "Assets", "track.wav");
            Assert.True(File.Exists(asset));
            var state = result.State!;
            var forest = state.Cues.Single(cue => cue.Cue == "forest");
            Assert.True(forest.Configured);
            Assert.True(forest.Valid);
            Assert.Equal("track.wav", forest.FileName);
        }
    }

    [Fact]
    public async Task RemoveRemovesAssociationButKeepsAsset()
    {
        var (temp, launch, _, _) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);
            await service.ImportAsync("forest", source);
            string asset = Path.Combine(temp.Root, "game", "Asher", "Mods", "Asher.Patching.MusicReplacer", "Assets", "track.wav");

            var result = await service.RemoveAsync("forest");

            Assert.True(result.Success, result.ErrorMessage);
            Assert.False(result.State!.Cues.Single(cue => cue.Cue == "forest").Configured);
            Assert.True(File.Exists(asset));
        }
    }

    [Fact]
    public async Task ImportInvalidConfigIsRefusedAndFileIsPreserved()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            string config = Path.Combine(module, "music-replacer.json");
            File.WriteAllText(config, "{broken");
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);

            var result = await service.ImportAsync("forest", source);

            Assert.False(result.Success);
            Assert.Equal("{broken", File.ReadAllText(config));
        }
    }

    [Fact]
    public async Task ImportRejectsUnsupportedWav()
    {
        var (temp, launch, _, _) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/bad.wav", "not a wav");
            var service = CreateService(launch);

            var result = await service.ImportAsync("forest", source);

            Assert.False(result.Success);
            Assert.False(File.Exists(Path.Combine(launch.GameFolder!, "Asher", "Mods", "Asher.Patching.MusicReplacer", "music-replacer.json")));
        }
    }

    [Fact]
    public async Task ImportSameAssetForTwoCuesReusesFileAndReportsShared()
    {
        var (temp, launch, _, _) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/shared.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);
            await service.ImportAsync("forest", source);
            var result = await service.ImportAsync("glade", source);
            Assert.True(result.Success, result.ErrorMessage);
            var assets = Directory.GetFiles(Path.Combine(launch.GameFolder!, "Asher", "Mods", "Asher.Patching.MusicReplacer", "Assets"), "*.wav");
            Assert.Single(assets);
            Assert.Contains("glade", result.State!.Cues.Single(cue => cue.Cue == "forest").SharedBy);
        }
    }

    [Fact]
    public async Task ImportMissingSourceIsRefused()
    {
        var (temp, launch, _, _) = CreateInstall();
        using (temp)
        {
            var service = CreateService(launch);
            var result = await service.ImportAsync("forest", Path.Combine(temp.Root, "missing.wav"));
            Assert.False(result.Success);
        }
    }

    [Fact]
    public async Task StateEscapesAndMissingAssetsAreReported()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            File.WriteAllText(Path.Combine(module, "music-replacer.json"),
                "{\"version\":1,\"replacements\":[" +
                "{\"cue\":\"forest\",\"asset\":\"../escape.wav\",\"enabled\":true}," +
                "{\"cue\":\"glade\",\"asset\":\"Assets/missing.wav\",\"enabled\":true}]}");
            var service = CreateService(launch);
            var state = await service.GetStateAsync();
            var forest = state.Cues.Single(cue => cue.Cue == "forest");
            var glade = state.Cues.Single(cue => cue.Cue == "glade");
            Assert.False(forest.Valid);
            Assert.Contains("escapes", forest.Error);
            Assert.False(glade.Valid);
            Assert.Contains("missing", glade.Error);
        }
    }

    [Fact]
    public async Task GainAbsentFieldReadsAsZeroDb()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            File.WriteAllText(Path.Combine(module, "music-replacer.json"),
                "{\"version\":1,\"replacements\":[{\"cue\":\"forest\",\"asset\":\"Assets/track.wav\",\"enabled\":true}]}");
            var service = CreateService(launch);
            var state = await service.GetStateAsync();
            Assert.True(state.ConfigValid, state.ConfigError);
            Assert.Equal(0, state.Cues.Single(cue => cue.Cue == "forest").GainDb);
        }
    }

    [Fact]
    public async Task GainSetPersistsAndOnlyAffectsThatCue()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);
            await service.ImportAsync("forest", source);
            await service.ImportAsync("glade", source);

            var result = await service.SetGainAsync("forest", -6);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(-6, result.State!.Cues.Single(cue => cue.Cue == "forest").GainDb);
            Assert.Equal(0, result.State.Cues.Single(cue => cue.Cue == "glade").GainDb);
            var reloaded = await service.GetStateAsync();
            Assert.Equal(-6, reloaded.Cues.Single(cue => cue.Cue == "forest").GainDb);
            Assert.Contains("\"gainDb\": -6", File.ReadAllText(Path.Combine(module, "music-replacer.json")));
        }
    }

    [Fact]
    public async Task GainZeroAndNonZeroResetRoundTrip()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);
            await service.ImportAsync("forest", source);

            Assert.True((await service.SetGainAsync("forest", 6)).Success);
            Assert.Equal(6, (await service.GetStateAsync()).Cues.Single(cue => cue.Cue == "forest").GainDb);
            Assert.True((await service.SetGainAsync("forest", 0)).Success);
            Assert.Equal(0, (await service.GetStateAsync()).Cues.Single(cue => cue.Cue == "forest").GainDb);
            Assert.Contains("\"gainDb\": 0", File.ReadAllText(Path.Combine(module, "music-replacer.json")));
        }
    }

    [Fact]
    public async Task GainRoundsToHalfDecibelSteps()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);
            await service.ImportAsync("forest", source);

            var result = await service.SetGainAsync("forest", -5.7);

            Assert.True(result.Success, result.ErrorMessage);
            Assert.Equal(-5.5, result.State!.Cues.Single(cue => cue.Cue == "forest").GainDb);
        }
    }

    [Theory]
    [InlineData(-24.5)]
    [InlineData(12.5)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public async Task GainRejectsValuesOutsideTheSupportedRange(double gainDb)
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);
            await service.ImportAsync("forest", source);
            string before = File.ReadAllText(Path.Combine(module, "music-replacer.json"));

            var result = await service.SetGainAsync("forest", gainDb);

            Assert.False(result.Success);
            Assert.Equal(before, File.ReadAllText(Path.Combine(module, "music-replacer.json")));
        }
    }

    [Fact]
    public async Task GainAcceptsExactLimits()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);
            await service.ImportAsync("forest", source);

            Assert.True((await service.SetGainAsync("forest", -24)).Success);
            Assert.True((await service.SetGainAsync("forest", 12)).Success);
            Assert.Equal(12, (await service.GetStateAsync()).Cues.Single(cue => cue.Cue == "forest").GainDb);
        }
    }

    [Fact]
    public async Task GainUnknownCueOrUnconfiguredCueFails()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);
            await service.ImportAsync("forest", source);

            Assert.False((await service.SetGainAsync("nope", -6)).Success);
            Assert.False((await service.SetGainAsync("glade", -6)).Success);
        }
    }

    [Fact]
    public async Task GainPreservesUnknownFieldsAndEntries()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            Directory.CreateDirectory(Path.Combine(module, "Assets"));
            WriteWav(Path.Combine(module, "Assets", "track.wav"));
            File.WriteAllText(Path.Combine(module, "music-replacer.json"),
                "{\"version\":1,\"customRoot\":42,\"replacements\":[" +
                "{\"cue\":\"forest\",\"asset\":\"Assets/track.wav\",\"enabled\":true,\"note\":\"keep me\"}," +
                "{\"cue\":\"future-cue\",\"asset\":\"Assets/track.wav\",\"enabled\":true,\"gainDb\":3}]}");
            var service = CreateService(launch);

            var result = await service.SetGainAsync("forest", -3);

            Assert.True(result.Success, result.ErrorMessage);
            string json = File.ReadAllText(Path.Combine(module, "music-replacer.json"));
            Assert.Contains("\"customRoot\": 42", json);
            Assert.Contains("\"note\": \"keep me\"", json);
            Assert.Contains("future-cue", json);
            Assert.Contains("\"gainDb\": -3", json);
        }
    }

    [Fact]
    public async Task GainInvalidStoredValueMarksConfigInvalid()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            Directory.CreateDirectory(Path.Combine(module, "Assets"));
            WriteWav(Path.Combine(module, "Assets", "track.wav"));
            File.WriteAllText(Path.Combine(module, "music-replacer.json"),
                "{\"version\":1,\"replacements\":[{\"cue\":\"forest\",\"asset\":\"Assets/track.wav\",\"enabled\":true,\"gainDb\":99}]}");
            var service = CreateService(launch);

            var state = await service.GetStateAsync();

            Assert.False(state.ConfigValid);
            Assert.Contains("gainDb", state.ConfigError);
        }
    }

    [Fact]
    public async Task GainWriteFailureLeavesConfigIntact()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            string source = temp.WriteFile("source/track.wav", string.Empty);
            WriteWav(source);
            var service = CreateService(launch);
            await service.ImportAsync("forest", source);
            string configPath = Path.Combine(module, "music-replacer.json");
            string before = File.ReadAllText(configPath);
            File.SetAttributes(configPath, FileAttributes.ReadOnly);
            try
            {
                var result = await service.SetGainAsync("forest", -6);

                Assert.False(result.Success);
                Assert.Equal(before, File.ReadAllText(configPath));
                Assert.Empty(Directory.GetFiles(module, "*.tmp"));
            }
            finally
            {
                File.SetAttributes(configPath, FileAttributes.Normal);
            }
        }
    }

    [Fact]
    public async Task ImportSupportsCompressedFormats()
    {
        var (temp, launch, _, module) = CreateInstall();
        using (temp)
        {
            string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "tone.m4a");
            string source = temp.WriteFile("source/theme.m4a", string.Empty);
            File.Copy(fixture, source, overwrite: true);
            var service = CreateService(launch);

            var result = await service.ImportAsync("forest", source);

            Assert.True(result.Success, result.ErrorMessage);
            string asset = Path.Combine(module, "Assets", "theme.m4a");
            Assert.True(File.Exists(asset));
            var forest = result.State!.Cues.Single(cue => cue.Cue == "forest");
            Assert.True(forest.Valid, forest.Error);
            Assert.Contains("AAC (M4A)", forest.Format);
        }
    }

    [Fact]
    public async Task InspectReportsCompressedMetadata()
    {
        var (temp, launch, _, _) = CreateInstall();
        using (temp)
        {
            string fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "tone.aac");
            string source = temp.WriteFile("source/theme.aac", string.Empty);
            File.Copy(fixture, source, overwrite: true);
            var service = CreateService(launch);

            var info = await service.InspectAsync(source);

            Assert.True(info.Success, info.ErrorMessage);
            Assert.Equal(44100, info.SampleRate);
            Assert.Equal(1, info.Channels);
            Assert.Contains("AAC (ADTS)", info.Format);
        }
    }

    private static void WriteWav(string path)    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        const int rate = 44100, channels = 2, frames = 100;
        int dataBytes = frames * channels * 2;
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8.ToArray());
        writer.Write(36 + dataBytes);
        writer.Write("WAVE"u8.ToArray());
        writer.Write("fmt "u8.ToArray());
        writer.Write(16);
        writer.Write((ushort)1);
        writer.Write((ushort)channels);
        writer.Write(rate);
        writer.Write(rate * channels * 2);
        writer.Write((ushort)(channels * 2));
        writer.Write((ushort)16);
        writer.Write("data"u8.ToArray());
        writer.Write(dataBytes);
        writer.Write(new byte[dataBytes]);
    }
}
