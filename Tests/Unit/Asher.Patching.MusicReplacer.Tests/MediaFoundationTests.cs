using System;
using System.IO;
using Asher.SDK.Audio;
using SdkMusicReplacer = Asher.SDK.Audio.MusicReplacer;
using Xunit;

namespace Asher.Patching.MusicReplacer.Tests
{
    public sealed class MediaFoundationReaderTests
    {
        public static TheoryData<string, int, int> SupportedFixtures => new TheoryData<string, int, int>
        {
            { "tone.mp3", 8000, 1 },
            { "tone.m4a", 44100, 2 },
            { "tone.aac", 44100, 1 },
            { "tone-float.wav", 48000, 2 },
            { "tone-24.wav", 44100, 1 },
            { "tone-adpcm.wav", 22050, 2 },
            { "tone-ima.wav", 22050, 1 },
            { "tone-alaw.wav", 8000, 1 },
            { "tone-mulaw.wav", 8000, 1 },
            { "tone-u8.wav", 44100, 2 }
        };

        [Theory]
        [MemberData(nameof(SupportedFixtures))]
        public void DecodesSupportedFormatsToPcm16(string fileName, int rate, int channels)
        {
            string path = FixturePath(fileName);
            using (var reader = PcmSourceFactory.Open(path, false))
            {
                Assert.Equal(rate, reader.SampleRate);
                Assert.Equal(channels, reader.Channels);
                var buffer = new byte[1024 * channels * 2];
                int frames = reader.ReadFrames(buffer, 1024);
                Assert.True(frames > 0, fileName + " did not decode any frames");
            }
        }

        [Fact]
        public void CompressedReaderLoopsByReopeningAtEndOfStream()
        {
            using (var reader = PcmSourceFactory.Open(FixturePath("tone.m4a"), true))
            {
                var buffer = new byte[30000 * 2 * 2];
                int frames = reader.ReadFrames(buffer, 30000);
                Assert.Equal(30000, frames);
                Assert.False(reader.Ended);
            }
        }

        [Fact]
        public void NonLoopingWavVariantsEndAtEof()
        {
            using (var reader = PcmSourceFactory.Open(FixturePath("tone-float.wav"), false))
            {
                var buffer = new byte[2048 * 2 * 2];
                int total = 0;
                int frames;
                while ((frames = reader.ReadFrames(buffer, 2048)) > 0)
                    total += frames;
                Assert.True(total > 10000, "expected roughly 0.35s at 48 kHz, got " + total);
                Assert.True(reader.Ended);
            }
        }

        [Fact]
        public void RejectsUnsupportedExtensionAndCorruptCompressedData()
        {
            Assert.Throws<MusicAssetException>(() => PcmSourceFactory.Open(FixturePath("unsupported.flac"), false));

            using (var dir = new TempDir())
            {
                string bad = Path.Combine(dir.Path, "bad.mp3");
                File.WriteAllBytes(bad, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 });
                Assert.Throws<MusicAssetException>(() => PcmSourceFactory.Open(bad, false));
                Assert.False(PcmSourceFactory.IsSupportedAsset(bad));
            }
        }

        private static string FixturePath(string fileName)
        {
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", fileName);
            Assert.True(File.Exists(path), "missing fixture: " + path);
            return path;
        }
    }

    public sealed class MusicReplacerCompatibilityTests : IDisposable
    {
        public void Dispose() => SdkMusicReplacer.Clear();

        [Fact]
        public void ConfigReadsLegacyLayoutWhenNewConfigIsMissing()
        {
            using (var dir = new TempDir())
            {
                string support = Path.Combine(dir.Path, "Asher.Patching.MusicReplacer");
                string legacy = Path.Combine(dir.Path, "Asher.Patching.MusicReplacer");
                Directory.CreateDirectory(support);
                Directory.CreateDirectory(legacy);
                WavWriter.Write(Path.Combine(legacy, "forest.wav"), 44100, 2, 100);
                File.WriteAllText(Path.Combine(legacy, "music-replacer.json"),
                    "{\"version\":1,\"replacements\":[{\"cue\":\"forest\",\"asset\":\"forest.wav\",\"enabled\":true}]}");

                var config = MusicReplacerConfig.Load(support);

                var cue = Assert.Single(config.Cues);
                Assert.Equal("forest", cue.Cue);
                Assert.Equal(Path.Combine(legacy, "forest.wav"), cue.AssetPath);
                Assert.Equal(legacy, config.ModuleDirectory);
                Assert.Equal(Path.Combine(support, "FAudio.dll"), config.NativePath);
                Assert.EndsWith("music-replacer.json", config.ConfigPath);
            }
        }

        [Fact]
        public void ConfigAcceptsCompressedAssets()
        {
            using (var dir = new TempDir())
            {
                string fixture = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "tone.m4a");
                File.Copy(fixture, Path.Combine(dir.Path, "theme.m4a"));
                File.WriteAllText(Path.Combine(dir.Path, "music-replacer.json"),
                    "{\"version\":1,\"replacements\":[{\"cue\":\"forest\",\"asset\":\"theme.m4a\",\"enabled\":true}]}");

                var config = MusicReplacerConfig.Load(dir.Path);

                Assert.Single(config.Cues);
            }
        }

        [Fact]
        public void LegacySdkApiForwardsToTheSameRegistry()
        {
            SdkMusicReplacer.Clear();
            string dir = Path.Combine(Path.GetDirectoryName(typeof(MusicReplacerCompatibilityTests).Assembly.Location)!, "TestData");
            Directory.CreateDirectory(dir);
            string asset = Path.Combine(dir, "legacy-api.wav");
            WavWriter.Write(asset, 44100, 2, 100);
#pragma warning disable CS0618
            Music.Replace("forest", "TestData/legacy-api.wav");
#pragma warning restore CS0618
            var item = Assert.Single(SdkMusicReplacer.GetReplacements());
            Assert.Equal(Path.GetFullPath(asset), item.AssetPath);
        }
    }
}
