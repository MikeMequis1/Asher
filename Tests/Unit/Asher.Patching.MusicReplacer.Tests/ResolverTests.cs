using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Asher.Patching.MusicReplacer;
using SdkMusicReplacer = Asher.SDK.Audio.MusicReplacer;
using Xunit;

namespace Asher.Patching.MusicReplacer.Tests
{
    public sealed class MusicReplacerResolverTests : IDisposable
    {
        private readonly List<string> _sdkFiles = new List<string>();

        public void Dispose()
        {
            SdkMusicReplacer.Clear();
            foreach (var file in _sdkFiles)
            {
                try { File.Delete(file); } catch { }
            }
        }

        [Fact]
        public void SdkOnlyReplacementUsesZeroDb()
        {
            using (var temp = new TempDir())
            {
                string sdkAsset = WriteSdkAsset();
                SdkMusicReplacer.Replace("forest", RelativeToTestDirectory(sdkAsset));

                var resolver = new MusicReplacerCueResolver(MusicReplacerConfig.Load(temp.Path));
                string assetPath;
                double gainDb;

                Assert.True(resolver.TryResolve("forest", out assetPath, out gainDb));
                Assert.Equal(sdkAsset, assetPath);
                Assert.Equal(0, gainDb);
            }
        }

        [Fact]
        public void ConfigOnlyReplacementUsesConfiguredGain()
        {
            using (var temp = new TempDir())
            {
                string configAsset = WriteAsset(temp.Path, "config.wav");
                WriteConfig(temp.Path, "forest", "config.wav", -6);

                var resolver = new MusicReplacerCueResolver(MusicReplacerConfig.Load(temp.Path));
                string assetPath;
                double gainDb;

                Assert.True(resolver.TryResolve("forest", out assetPath, out gainDb));
                Assert.Equal(configAsset, assetPath);
                Assert.Equal(-6, gainDb);
            }
        }

        [Theory]
        [InlineData(6)]
        [InlineData(-3)]
        public void SdkAssetWinsButDeclarativeGainIsPreserved(double gainDb)
        {
            using (var temp = new TempDir())
            {
                string sdkAsset = WriteSdkAsset();
                WriteAsset(temp.Path, "config.wav");
                SdkMusicReplacer.Replace("forest", RelativeToTestDirectory(sdkAsset));
                WriteConfig(temp.Path, "forest", "config.wav", gainDb);

                var resolver = new MusicReplacerCueResolver(MusicReplacerConfig.Load(temp.Path));
                string assetPath;
                double resolvedGainDb;

                Assert.True(resolver.TryResolve("forest", out assetPath, out resolvedGainDb));
                Assert.Equal(sdkAsset, assetPath);
                Assert.Equal(gainDb, resolvedGainDb);
            }
        }

        [Fact]
        public void MissingDeclarativeEntryKeepsSdkDefaultGain()
        {
            using (var temp = new TempDir())
            {
                string sdkAsset = WriteSdkAsset();
                WriteAsset(temp.Path, "config.wav");
                SdkMusicReplacer.Replace("forest", RelativeToTestDirectory(sdkAsset));
                WriteConfig(temp.Path, "glade", "config.wav", 6);

                var resolver = new MusicReplacerCueResolver(MusicReplacerConfig.Load(temp.Path));
                string assetPath;
                double gainDb;

                Assert.True(resolver.TryResolve("forest", out assetPath, out gainDb));
                Assert.Equal(sdkAsset, assetPath);
                Assert.Equal(0, gainDb);
            }
        }

        [Fact]
        public void InvalidSdkAssetFallsBackToConfigAssetAndGain()
        {
            using (var temp = new TempDir())
            {
                string sdkAsset = WriteSdkAsset();
                string configAsset = WriteAsset(temp.Path, "config.wav");
                SdkMusicReplacer.Replace("forest", RelativeToTestDirectory(sdkAsset));
                WriteConfig(temp.Path, "forest", "config.wav", 4.5);
                File.Delete(sdkAsset);

                var resolver = new MusicReplacerCueResolver(MusicReplacerConfig.Load(temp.Path));
                string assetPath;
                double gainDb;

                Assert.True(resolver.TryResolve("forest", out assetPath, out gainDb));
                Assert.Equal(configAsset, assetPath);
                Assert.Equal(4.5, gainDb);
            }
        }

        private string WriteSdkAsset()
        {
            string directory = Path.Combine(
                Path.GetDirectoryName(typeof(MusicReplacerResolverTests).Assembly.Location), "TestData");
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "resolver-" + Guid.NewGuid().ToString("N") + ".wav");
            WavWriter.Write(path, 44100, 2, 100);
            _sdkFiles.Add(path);
            return path;
        }

        private static string WriteAsset(string directory, string fileName)
        {
            string path = Path.Combine(directory, fileName);
            WavWriter.Write(path, 44100, 2, 100);
            return path;
        }

        private static void WriteConfig(string directory, string cue, string asset, double gainDb)
        {
            File.WriteAllText(Path.Combine(directory, "music-replacer.json"),
                "{\"version\":1,\"replacements\":[{\"cue\":\"" + cue + "\",\"asset\":\"" + asset +
                "\",\"enabled\":true,\"gainDb\":" + gainDb.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}]}");
        }

        private static string RelativeToTestDirectory(string absolutePath)
        {
            string root = Path.GetFullPath(
                Path.GetDirectoryName(typeof(MusicReplacerResolverTests).Assembly.Location))
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string full = Path.GetFullPath(absolutePath);
            Assert.StartsWith(root + Path.DirectorySeparatorChar, full, StringComparison.OrdinalIgnoreCase);
            return full.Substring(root.Length + 1);
        }
    }

    [AttributeUsage(AttributeTargets.Method)]
    public sealed class AudioHardwareFactAttribute : FactAttribute
    {
        public AudioHardwareFactAttribute()
        {
            string reason = FAudioHardwareProbe.NoDeviceReason();
            if (reason != null) Skip = reason;
        }
    }

    internal static class FAudioHardwareProbe
    {
        public static string NoDeviceReason()
        {
            string nativePath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "native", "FAudio.dll");
            string error;
            if (!NativeLoader.Ensure(nativePath, out error)) return null;

            IntPtr audio;
            uint hr = FAudioNative.FAudioCreate(out audio, 0, FAudioNative.DefaultProcessor);
            if (hr != 0) return null;
            try
            {
                uint count;
                hr = FAudioNative.GetDeviceCount(audio, out count);
                if (hr != 0) return null;
                return count == 0
                    ? "No audio output device is available for the FAudio hardware integration test."
                    : null;
            }
            finally
            {
                FAudioNative.Release(audio);
            }
        }
    }

    public sealed class FAudioBackendVolumeTests
    {
        [DllImport(FAudioNative.Dll, CallingConvention = CallingConvention.Cdecl, EntryPoint = "FAudioVoice_GetVolume")]
        private static extern void GetVolume(IntPtr voice, out float volume);

        [Theory]
        [InlineData(-1f, 0f)]
        [InlineData(0f, 0f)]
        [InlineData(0.5f, 0.5f)]
        [InlineData(1f, 1f)]
        [InlineData(3.981f, 3.981f)]
        [InlineData(16777216f, 16777216f)]
        public void NormalizeVolumePreservesSupportedRatios(float input, float expected)
        {
            Assert.Equal(expected, FAudioBackend.NormalizeVolume(input));
        }

        [Fact]
        public void NormalizeVolumeBoundsNonFiniteAndHugeValues()
        {
            Assert.Equal(0f, FAudioBackend.NormalizeVolume(float.NaN));
            Assert.Equal(FAudioNative.MaxVolumeLevel, FAudioBackend.NormalizeVolume(float.PositiveInfinity));
            Assert.Equal(FAudioNative.MaxVolumeLevel, FAudioBackend.NormalizeVolume(float.MaxValue));
        }

        [AudioHardwareFact]
        public void RealBackendReceivesGainThroughPlaybackForAllFormats()
        {
            string nativePath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "native", "FAudio.dll");
            string error;
            Assert.True(NativeLoader.Ensure(nativePath, out error), error);

            var formats = new[]
            {
                Tuple.Create("wav-pcm16", (string)null),
                Tuple.Create("wav-mf-float", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "tone-float.wav")),
                Tuple.Create("mp3", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "tone.mp3")),
                Tuple.Create("m4a-aac", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "tone.m4a")),
                Tuple.Create("aac-adts", Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", "tone.aac"))
            };
            FieldInfo voiceField = typeof(PlaybackInstance).GetField(
                "_voice", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(voiceField);
            float expectedBase = (float)(CueVolumeMap.GainFor("forest") * GainMath.FromDb(6));
            using (var backend = new FAudioBackend(0))
            {
                foreach (var format in formats)
                {
                    using (var temp = new TempDir())
                    {
                        string path = format.Item2;
                        if (path == null)
                        {
                            path = Path.Combine(temp.Path, "tone.wav");
                            WavWriter.Write(path, 44100, 2, 100);
                        }
                        using (var source = PcmSourceFactory.Open(path, true))
                        {
                            var options = new AudioStreamOptions
                            {
                                BufferMilliseconds = 250,
                                BufferCount = 2,
                                Loop = true,
                                Volume = expectedBase
                            };
                            using (var instance = new PlaybackInstance(backend, source, "forest", options))
                            {
                                IntPtr voice = (IntPtr)voiceField.GetValue(instance);
                                float actual;
                                GetVolume(voice, out actual);
                                Assert.InRange(actual, expectedBase - 0.001f, expectedBase + 0.001f);

                                instance.SetVolume(0.5f);
                                GetVolume(voice, out actual);
                                Assert.InRange(actual, expectedBase * 0.5f - 0.001f, expectedBase * 0.5f + 0.001f);
                                Assert.True(actual > 0f, format.Item1 + " effective volume missing");
                            }
                        }
                    }
                }
            }
        }

        [AudioHardwareFact]
        public void PositiveGainAboveUnityIsPreservedByBackend()
        {
            string nativePath = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory, "native", "FAudio.dll");
            string error;
            Assert.True(NativeLoader.Ensure(nativePath, out error), error);

            using (var backend = new FAudioBackend(0))
            {
                var voice = backend.CreateSource(FAudioBackend.Pcm16Format(44100, 2));
                try
                {
                    backend.SetVolume(voice, 3.981f);
                    float actual;
                    GetVolume(voice, out actual);
                    Assert.InRange(actual, 3.97f, 3.99f);

                    backend.SetVolume(voice, float.NaN);
                    GetVolume(voice, out actual);
                    Assert.Equal(0f, actual);

                    backend.SetVolume(voice, -2f);
                    GetVolume(voice, out actual);
                    Assert.Equal(0f, actual);

                    backend.SetVolume(voice, float.PositiveInfinity);
                    GetVolume(voice, out actual);
                    Assert.Equal(FAudioNative.MaxVolumeLevel, actual);
                }
                finally
                {
                    backend.DestroyVoice(voice);
                }
            }
        }
    }
}
