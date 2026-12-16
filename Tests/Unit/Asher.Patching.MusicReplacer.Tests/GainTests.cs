using System.IO;
using Xunit;

namespace Asher.Patching.MusicReplacer.Tests
{
    public sealed class GainMathTests
    {
        [Theory]
        [InlineData(-12, 0.251188643150958)]
        [InlineData(-6, 0.501187233627272)]
        [InlineData(0, 1.0)]
        [InlineData(6, 1.99526231496888)]
        [InlineData(12, 3.98107170553497)]
        public void FromDbMatchesTheDecibelTable(double gainDb, double expected)
        {
            Assert.Equal(expected, GainMath.FromDb(gainDb), 6);
        }

        [Fact]
        public void FromDbZeroIsExactlyUnity()
        {
            Assert.Equal(1.0, GainMath.FromDb(0));
        }

        [Fact]
        public void IsValidAcceptsLimitsAndRejectsOutside()
        {
            Assert.True(GainMath.IsValid(-24));
            Assert.True(GainMath.IsValid(12));
            Assert.True(GainMath.IsValid(0));
            Assert.False(GainMath.IsValid(-24.5));
            Assert.False(GainMath.IsValid(12.5));
            Assert.False(GainMath.IsValid(double.NaN));
            Assert.False(GainMath.IsValid(double.PositiveInfinity));
            Assert.False(GainMath.IsValid(double.NegativeInfinity));
        }

        [Fact]
        public void UserGainMultipliesTheShippedCueGainOnce()
        {
            double cueGain = CueVolumeMap.GainFor("forest");
            Assert.Equal(cueGain * GainMath.FromDb(0), cueGain, 6);
            Assert.Equal(0.33306, cueGain * GainMath.FromDb(6), 5);
            Assert.Equal(0.083661, cueGain * GainMath.FromDb(-6), 5);
        }
    }

    public sealed class GainConfigTests
    {
        [Fact]
        public void LoadWithGainDbResolvesValue()
        {
            using (var dir = new TempDir())
            {
                WavWriter.Write(Path.Combine(dir.Path, "forest.wav"), 44100, 2, 100);
                File.WriteAllText(Path.Combine(dir.Path, "music-replacer.json"),
                    "{\"version\":1,\"replacements\":[{\"cue\":\"forest\",\"asset\":\"forest.wav\",\"enabled\":true,\"gainDb\":-6}]}");
                var config = MusicReplacerConfig.Load(dir.Path);
                Assert.Single(config.Cues);
                Assert.Equal(-6, config.Cues[0].GainDb);
            }
        }

        [Fact]
        public void LoadWithoutGainDbIsZeroDb()
        {
            using (var dir = new TempDir())
            {
                WavWriter.Write(Path.Combine(dir.Path, "forest.wav"), 44100, 2, 100);
                File.WriteAllText(Path.Combine(dir.Path, "music-replacer.json"),
                    "{\"version\":1,\"replacements\":[{\"cue\":\"forest\",\"asset\":\"forest.wav\",\"enabled\":true}]}");
                var config = MusicReplacerConfig.Load(dir.Path);
                Assert.Equal(0, Assert.Single(config.Cues).GainDb);
            }
        }

        [Fact]
        public void LoadOutOfRangeGainDbSkipsTheEntry()
        {
            using (var dir = new TempDir())
            {
                WavWriter.Write(Path.Combine(dir.Path, "forest.wav"), 44100, 2, 100);
                File.WriteAllText(Path.Combine(dir.Path, "music-replacer.json"),
                    "{\"version\":1,\"replacements\":[{\"cue\":\"forest\",\"asset\":\"forest.wav\",\"enabled\":true,\"gainDb\":99}]}");
                var config = MusicReplacerConfig.Load(dir.Path);
                Assert.Empty(config.Cues);
            }
        }

        [Fact]
        public void ResolverReportsTheConfiguredGain()
        {
            using (var dir = new TempDir())
            {
                WavWriter.Write(Path.Combine(dir.Path, "forest.wav"), 44100, 2, 100);
                File.WriteAllText(Path.Combine(dir.Path, "music-replacer.json"),
                    "{\"version\":1,\"replacements\":[{\"cue\":\"forest\",\"asset\":\"forest.wav\",\"enabled\":true,\"gainDb\":3}]}");
                var resolver = new MusicReplacerCueResolver(MusicReplacerConfig.Load(dir.Path));
                string path;
                double gainDb;
                Assert.True(resolver.TryResolve("forest", out path, out gainDb));
                Assert.Equal(3, gainDb);
                Assert.EndsWith("forest.wav", path);

                double otherGainDb;
                Assert.False(resolver.TryResolve("glade", out path, out otherGainDb));
                Assert.Equal(0, otherGainDb);
            }
        }
    }
}
