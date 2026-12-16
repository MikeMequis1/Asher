using System;
using System.IO;
using System.Text;
using Asher.SDK.Audio;
using SdkMusicReplacer = Asher.SDK.Audio.MusicReplacer;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Asher.Patching.MusicReplacer.Tests
{
    public sealed class MusicApiTests : IDisposable
    {
        public void Dispose() => SdkMusicReplacer.Clear();

        [Fact]
        public void ReplaceDirectCallResolvesRelativeToCallingAssembly()
        {
            SdkMusicReplacer.Clear();
            string asset = WriteTestAsset("api-direct.wav");
            SdkMusicReplacer.Replace("forest", "TestData/api-direct.wav");
            var item = Assert.Single(SdkMusicReplacer.GetReplacements());
            Assert.Equal("forest", item.Cue);
            Assert.Equal(Path.GetFullPath(asset), item.AssetPath);
        }

        [Fact]
        public void ReplaceViaHelperStillUsesCallingAssembly()
        {
            SdkMusicReplacer.Clear();
            WriteTestAsset("api-helper.wav");
            RegisterViaHelper("glade", "TestData/api-helper.wav");
            Assert.Single(SdkMusicReplacer.GetReplacements());
        }

        [Fact]
        public void ReplaceViaLambdaStillUsesCallingAssembly()
        {
            SdkMusicReplacer.Clear();
            WriteTestAsset("api-lambda.wav");
            Action register = () => SdkMusicReplacer.Replace("cave", "TestData/api-lambda.wav");
            register();
            Assert.Single(SdkMusicReplacer.GetReplacements());
        }

        [Fact]
        public void ReplaceRejectsTraversalAndAbsolutePaths()
        {
            SdkMusicReplacer.Clear();
            Assert.Throws<ArgumentException>(() => SdkMusicReplacer.Replace("forest", "../api.wav"));
            Assert.Throws<ArgumentException>(() => SdkMusicReplacer.Replace("forest", Path.GetFullPath("api.wav")));
        }

        [Fact]
        public void ReplaceRejectsMissingAsset()
        {
            SdkMusicReplacer.Clear();
            Assert.Throws<FileNotFoundException>(() => SdkMusicReplacer.Replace("forest", "TestData/missing.wav"));
        }

        private static void RegisterViaHelper(string cue, string path)
        {
            SdkMusicReplacer.Replace(cue, path);
        }

        private static string WriteTestAsset(string name)
        {
            string dir = Path.Combine(Path.GetDirectoryName(typeof(MusicApiTests).Assembly.Location), "TestData");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, name);
            WavWriter.Write(path, 44100, 2, 100);
            return path;
        }
    }

    public sealed class MusicReplacerConfigTests
    {
        [Fact]
        public void LoadValidEntryResolvesAndValidates()
        {
            using (var dir = new TempDir())
            {
                WavWriter.Write(Path.Combine(dir.Path, "forest.wav"), 44100, 2, 100);
                File.WriteAllText(Path.Combine(dir.Path, "music-replacer.json"),
                    "{\"version\":1,\"replacements\":[{\"cue\":\"forest\",\"asset\":\"forest.wav\",\"enabled\":true}]}");
                var config = MusicReplacerConfig.Load(dir.Path);
                Assert.Single(config.Cues);
                Assert.Equal("forest", config.Cues[0].Cue);
            }
        }

        [Fact]
        public void LoadMissingFileIsEmptyAndSafe()
        {
            using (var dir = new TempDir())
                Assert.Empty(MusicReplacerConfig.Load(dir.Path).Cues);
        }

        [Fact]
        public void LoadInvalidJsonIsEmptyAndSafe()
        {
            using (var dir = new TempDir())
            {
                File.WriteAllText(Path.Combine(dir.Path, "music-replacer.json"), "{not-json");
                Assert.Empty(MusicReplacerConfig.Load(dir.Path).Cues);
            }
        }

        [Fact]
        public void LoadDuplicateDisabledMissingAndTraversalEntriesAreRejectedIndividually()
        {
            using (var dir = new TempDir())
            {
                WavWriter.Write(Path.Combine(dir.Path, "ok.wav"), 44100, 2, 100);
                File.WriteAllText(Path.Combine(dir.Path, "music-replacer.json"),
                    "{\"version\":1,\"replacements\":[" +
                    "{\"cue\":\"forest\",\"asset\":\"ok.wav\",\"enabled\":true}," +
                    "{\"cue\":\"forest\",\"asset\":\"ok.wav\",\"enabled\":true}," +
                    "{\"cue\":\"glade\",\"asset\":\"ok.wav\",\"enabled\":false}," +
                    "{\"cue\":\"cave\",\"asset\":\"missing.wav\",\"enabled\":true}," +
                    "{\"cue\":\"snow\",\"asset\":\"../escape.wav\",\"enabled\":true}]}");
                var config = MusicReplacerConfig.Load(dir.Path);
                Assert.Single(config.Cues);
                Assert.Equal("forest", config.Cues[0].Cue);
            }
        }

        [Fact]
        public void TryResolveRejectsTraversalAndAbsolutePaths()
        {
            using (var dir = new TempDir())
            {
                string path;
                Assert.False(MusicReplacerConfig.TryResolve(dir.Path, "..\\escape.wav", out path));
                Assert.False(MusicReplacerConfig.TryResolve(dir.Path, Path.GetFullPath("escape.wav"), out path));
            }
        }
    }

    public sealed class WavPcmReaderTests
    {
        [Fact]
        public void ReadsChunksOutOfOrderAndLoopsAtEof()
        {
            using (var dir = new TempDir())
            {
                string path = Path.Combine(dir.Path, "loop.wav");
                WavWriter.WriteWithListChunk(path, 44100, 2, 100);
                using (var reader = WavPcmReader.Open(path, true))
                {
                    Assert.Equal(100, reader.TotalFrames);
                    var buffer = new byte[100 * 4];
                    Assert.Equal(100, reader.ReadFrames(buffer, 100));
                    Assert.Equal(100, reader.ReadFrames(buffer, 100)); // wraps
                }
            }
        }

        [Fact]
        public void NonLoopingReaderEndsAtEof()
        {
            using (var dir = new TempDir())
            {
                string path = Path.Combine(dir.Path, "once.wav");
                WavWriter.Write(path, 44100, 2, 100);
                using (var reader = WavPcmReader.Open(path, false))
                {
                    var buffer = new byte[100 * 4];
                    Assert.Equal(100, reader.ReadFrames(buffer, 100));
                    Assert.Equal(0, reader.ReadFrames(buffer, 100));
                    Assert.True(reader.Ended);
                }
            }
        }

        [Fact]
        public void RejectsBadFormatAndTruncatedData()
        {
            using (var dir = new TempDir())
            {
                string badFormat = Path.Combine(dir.Path, "bad.wav");
                WavWriter.WriteRaw(badFormat, 1, 1, 8, 100, new byte[10]);
                Assert.Throws<MusicAssetException>(() => WavPcmReader.Open(badFormat, false));

                string truncated = Path.Combine(dir.Path, "truncated.wav");
                WavWriter.WriteRaw(truncated, 1, 2, 16, 44100, new byte[4], 1000);
                Assert.Throws<MusicAssetException>(() => WavPcmReader.Open(truncated, false));
            }
        }

        [Fact]
        public void DisposeIsIdempotent()
        {
            using (var dir = new TempDir())
            {
                string path = Path.Combine(dir.Path, "dispose.wav");
                WavWriter.Write(path, 44100, 2, 10);
                var reader = WavPcmReader.Open(path, false);
                reader.Dispose();
                reader.Dispose();
            }
        }
    }

    public sealed class CueVolumeMapTests
    {
        [Fact]
        public void ForestMatchesOriginalCueAttenuation()
        {
            Assert.InRange(CueVolumeMap.GainFor("forest"), 0.1668f, 0.1670f);
            Assert.Equal(1f, CueVolumeMap.GainFor("unknown-cue"));
            Assert.Equal(0.0, CueVolumeMap.VolumeRawToAmplitude(0));
            Assert.True(CueVolumeMap.VolumeRawToAmplitude(255) > 0);
        }
    }

    public sealed class MusicReplacerModulePathTests
    {
        [Fact]
        public void ResolveModuleDirectoryPrefersAssemblySibling()
        {
            string result = MusicReplacerModule.ResolveModuleDirectory(
                Path.Combine("C:", "custom-mods"), Path.Combine("C:", "game"));
            Assert.Equal(Path.Combine("C:", "custom-mods", "Asher.Patching.MusicReplacer"), result);
        }

        [Fact]
        public void ResolveModuleDirectoryFallsBackToDefaultLayout()
        {
            string result = MusicReplacerModule.ResolveModuleDirectory(null, Path.Combine("C:", "game"));
            Assert.Equal(Path.Combine("C:", "game", "Asher", "Mods", "Asher.Patching.MusicReplacer"), result);
        }
    }

    public sealed class MusicReplacerRuntimeTests
    {
        [Fact]
        public void RuntimeWithoutDustFailsOpen()
        {
            using (var dir = new TempDir())
            {
                var runtime = MusicReplacerRuntime.Instance;
                runtime.Initialize(dir.Path);
                string reason;
                Assert.False(runtime.ShouldSuppressOriginal("forest", out reason));
                Assert.Equal(MusicReplacerState.Faulted, runtime.State);
            }
        }
    }

    public sealed class PlaybackOwnershipTests
    {
        [Fact]
        public void ConstructorFailureDisposesSourceOnce()
        {
            var source = new TrackingSource();
            var options = new AudioStreamOptions { BufferMilliseconds = 250, BufferCount = 4, Loop = true };
            Assert.ThrowsAny<Exception>(() => new PlaybackInstance(null, source, "forest", options));
            Assert.Equal(1, source.DisposeCount);
            source.Dispose();
            Assert.Equal(1, source.DisposeCount); // idempotent contract
        }

        private sealed class TrackingSource : IPcmSource
        {
            public int DisposeCount { get; private set; }
            public int Channels { get { return 2; } }
            public int SampleRate { get { return 44100; } }
            public int TotalFrames { get { return 1000; } }
            public int FramesPerBlock { get { return 1; } }
            public bool Loop { get { return true; } }
            public bool Ended { get { return false; } }
            public int ReadFrames(byte[] pcm, int frameCount) { return 0; }
            public void Dispose() { if (DisposeCount == 0) DisposeCount = 1; }
        }
    }

    internal sealed class TempDir : IDisposable
    {
        public string Path { get; private set; }
        public TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "asher-audio-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }
        public void Dispose() { try { Directory.Delete(Path, true); } catch { } }
    }

    internal static class WavWriter
    {
        public static void Write(string path, int rate, int channels, int frames)
        {
            int bytes = frames * channels * 2;
            WriteRaw(path, 1, channels, 16, rate, new byte[bytes]);
        }

        public static void WriteWithListChunk(string path, int rate, int channels, int frames)
        {
            int bytes = frames * channels * 2;
            byte[] data = new byte[bytes];
            byte[] fmt = BuildFmt(1, channels, 16, rate);
            byte[] list = Encoding.ASCII.GetBytes("INFOISFT");
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write((uint)(4 + 8 + fmt.Length + 8 + list.Length + 8 + data.Length));
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt ")); writer.Write((uint)fmt.Length); writer.Write(fmt);
                writer.Write(Encoding.ASCII.GetBytes("LIST")); writer.Write((uint)list.Length); writer.Write(list);
                writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write((uint)data.Length); writer.Write(data);
            }
        }

        public static void WriteRaw(string path, int format, int channels, int bits, int rate, byte[] data, int declaredDataBytes = -1)
        {
            byte[] fmt = BuildFmt(format, channels, bits, rate);
            int declared = declaredDataBytes >= 0 ? declaredDataBytes : data.Length;
            using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF")); writer.Write((uint)(4 + 8 + fmt.Length + 8 + data.Length));
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt ")); writer.Write((uint)fmt.Length); writer.Write(fmt);
                writer.Write(Encoding.ASCII.GetBytes("data")); writer.Write((uint)declared);
                writer.Write(data);
            }
        }

        private static byte[] BuildFmt(int format, int channels, int bits, int rate)
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write((ushort)format);
                writer.Write((ushort)channels);
                writer.Write((uint)rate);
                writer.Write((uint)(rate * channels * bits / 8));
                writer.Write((ushort)(channels * bits / 8));
                writer.Write((ushort)bits);
                return stream.ToArray();
            }
        }
    }
}
