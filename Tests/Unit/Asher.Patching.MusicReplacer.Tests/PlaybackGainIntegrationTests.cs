using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Asher.Patching.MusicReplacer;
using Xunit;

namespace Asher.Patching.MusicReplacer.Tests
{
    public sealed class PlaybackGainIntegrationTests
    {
        private static readonly double[] GainSteps = { -12, -6, 0, 6, 12 };

        public static TheoryData<string, string, int, int, double> FormatGainMatrix()
        {
            var data = new TheoryData<string, string, int, int, double>();
            foreach (var format in Formats())
            foreach (var gainDb in GainSteps)
                data.Add(format.Item1, format.Item2, format.Item3, format.Item4, gainDb);
            return data;
        }

        public static TheoryData<string, string, int, int> FormatData()
        {
            var data = new TheoryData<string, string, int, int>();
            foreach (var format in Formats())
                data.Add(format.Item1, format.Item2, format.Item3, format.Item4);
            return data;
        }

        private static IEnumerable<Tuple<string, string, int, int>> Formats()
        {
            yield return Tuple.Create("wav-pcm16", string.Empty, 44100, 2);
            yield return Tuple.Create("wav-mf-float", "tone-float.wav", 48000, 2);
            yield return Tuple.Create("mp3", "tone.mp3", 8000, 1);
            yield return Tuple.Create("m4a-aac", "tone.m4a", 44100, 2);
            yield return Tuple.Create("aac-adts", "tone.aac", 44100, 1);
        }

        [Theory]
        [MemberData(nameof(FormatGainMatrix))]
        public void GainIsAppliedToEverySupportedFormat(
            string format, string fixture, int sampleRate, int channels, double gainDb)
        {
            using (var temp = new TempDir())
            {
                byte[] pcm16Source = null;
                string path;
                if (fixture.Length == 0)
                {
                    pcm16Source = BuildPcm16Tone(2000, channels);
                    path = Path.Combine(temp.Path, "tone.wav");
                    WavWriter.WriteRaw(path, 1, channels, 16, sampleRate, pcm16Source);
                }
                else
                {
                    path = FixturePath(fixture);
                }

                using (var source = PcmSourceFactory.Open(path, true))
                {
                    Assert.Equal(sampleRate, source.SampleRate);
                    Assert.Equal(channels, source.Channels);

                    float expectedBase = (float)(CueVolumeMap.GainFor("forest") * GainMath.FromDb(gainDb));
                    var options = new AudioStreamOptions
                    {
                        BufferMilliseconds = 250,
                        BufferCount = 2,
                        Loop = true,
                        Volume = expectedBase
                    };
                    var backend = new FakeVoiceBackend();
                    using (var instance = new PlaybackInstance(backend, source, "forest", options))
                    {
                        Assert.InRange(instance.BaseVolume, expectedBase - 1e-5f, expectedBase + 1e-5f);

                        int expectedFrames = options.BufferFrames(source.SampleRate, source.FramesPerBlock);
                        int expectedBytes = expectedFrames * channels * 2;

                        lock (backend.Sync)
                        {
                            Assert.NotEmpty(backend.Volumes);
                            Assert.InRange(backend.Volumes[0], expectedBase - 1e-5f, expectedBase + 1e-5f);
                            Assert.True(backend.Buffers.Count >= 2, format + " should submit the prepared buffer pool");
                            var first = backend.Buffers[0];
                            Assert.Equal((uint)expectedBytes, first.AudioBytes);
                            Assert.Equal((uint)expectedFrames, first.PlayLength);
                            Assert.True(first.Pcm.Length == expectedBytes, format + " PCM byte count");
                            byte[] submittedPcm = backend.Buffers.SelectMany(item => item.Pcm).ToArray();
                            Assert.Contains(submittedPcm, value => value != 0);

                            if (pcm16Source != null)
                            {
                                int prefix = Math.Min(expectedBytes, pcm16Source.Length);
                                Assert.Equal(
                                    pcm16Source.Take(prefix).ToArray(),
                                    first.Pcm.Take(prefix).ToArray());
                            }
                        }

                        instance.SetVolume(0.5f);
                        lock (backend.Sync)
                        {
                            float last = backend.Volumes[backend.Volumes.Count - 1];
                            Assert.InRange(last, expectedBase * 0.5f - 1e-5f, expectedBase * 0.5f + 1e-5f);
                        }
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(FormatData))]
        public void PositiveGainAboveUnityReachesBackendUnclamped(
            string format, string fixture, int sampleRate, int channels)
        {
            using (var temp = new TempDir())
            {
                string path;
                if (fixture.Length == 0)
                {
                    path = Path.Combine(temp.Path, "tone.wav");
                    WavWriter.WriteRaw(path, 1, channels, 16, sampleRate, BuildPcm16Tone(2000, channels));
                }
                else
                {
                    path = FixturePath(fixture);
                }

                using (var source = PcmSourceFactory.Open(path, true))
                {
                    float expectedBase = (float)(CueVolumeMap.GainFor("hyperdub") * GainMath.FromDb(12));
                    Assert.True(expectedBase > 1f, format + " expected gain must exceed unity");
                    var options = new AudioStreamOptions
                    {
                        BufferMilliseconds = 250,
                        BufferCount = 2,
                        Loop = true,
                        Volume = expectedBase
                    };
                    var backend = new FakeVoiceBackend();
                    using (var instance = new PlaybackInstance(backend, source, "hyperdub", options))
                    {
                        Assert.InRange(instance.BaseVolume, expectedBase - 1e-5f, expectedBase + 1e-5f);
                        instance.SetVolume(1f);
                        lock (backend.Sync)
                        {
                            Assert.True(backend.Volumes.Count >= 2);
                            foreach (var volume in backend.Volumes)
                                Assert.InRange(volume, expectedBase - 1e-5f, expectedBase + 1e-5f);
                        }
                    }
                }
            }
        }

        [Theory]
        [MemberData(nameof(FormatData))]
        public void DecodedPcmIsNotPreScaledByGain(
            string format, string fixture, int sampleRate, int channels)
        {
            using (var temp = new TempDir())
            {
                string path;
                if (fixture.Length == 0)
                {
                    path = Path.Combine(temp.Path, "tone.wav");
                    WavWriter.WriteRaw(path, 1, channels, 16, sampleRate, BuildPcm16Tone(2000, channels));
                }
                else
                {
                    path = FixturePath(fixture);
                }

                byte[] reference = null;
                foreach (var gainDb in GainSteps)
                {
                    using (var source = PcmSourceFactory.Open(path, true))
                    {
                        float expectedBase = (float)(CueVolumeMap.GainFor("forest") * GainMath.FromDb(gainDb));
                        var options = new AudioStreamOptions
                        {
                            BufferMilliseconds = 250,
                            BufferCount = 2,
                            Loop = true,
                            Volume = expectedBase
                        };
                        var backend = new FakeVoiceBackend();
                        using (var instance = new PlaybackInstance(backend, source, "forest", options))
                        {
                            byte[] submittedPcm;
                            lock (backend.Sync)
                                submittedPcm = backend.Buffers.SelectMany(item => item.Pcm).ToArray();
                            if (reference == null)
                                reference = submittedPcm;
                            else
                                Assert.True(reference.SequenceEqual(submittedPcm),
                                    format + " decoded PCM changed at " + gainDb + " dB");
                        }
                    }
                }
                Assert.NotNull(reference);
                Assert.NotEmpty(reference);
            }
        }

        private static string FixturePath(string fileName) =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Fixtures", fileName);

        private static byte[] BuildPcm16Tone(int frames, int channels)
        {
            byte[] bytes = new byte[frames * channels * 2];
            int offset = 0;
            for (int frame = 0; frame < frames; frame++)
            {
                double phase = 2.0 * Math.PI * 440.0 * frame / 44100.0;
                short sample = (short)(Math.Sin(phase) * 12000);
                for (int channel = 0; channel < channels; channel++)
                {
                    bytes[offset++] = (byte)(sample & 0xFF);
                    bytes[offset++] = (byte)((sample >> 8) & 0xFF);
                }
            }
            return bytes;
        }
    }

    internal sealed class FakeVoiceBackend : IVoiceBackend
    {
        internal sealed class SubmittedBuffer
        {
            public uint AudioBytes;
            public uint PlayLength;
            public byte[] Pcm;
        }

        private readonly object _sync = new object();

        public object Sync { get { return _sync; } }
        public List<float> Volumes = new List<float>();
        public List<SubmittedBuffer> Buffers = new List<SubmittedBuffer>();

        public IntPtr CreateSource(FAudioNative.WaveFormatEx format)
        {
            return new IntPtr(12345);
        }

        public void Submit(IntPtr voice, ref FAudioNative.Buffer buffer)
        {
            byte[] pcm = new byte[buffer.AudioBytes];
            if (buffer.AudioBytes > 0)
                Marshal.Copy(buffer.pAudioData, pcm, 0, pcm.Length);
            Buffers.Add(new SubmittedBuffer
            {
                AudioBytes = buffer.AudioBytes,
                PlayLength = buffer.PlayLength,
                Pcm = pcm
            });
        }

        public void Start(IntPtr voice) { }
        public void Pause(IntPtr voice) { }
        public void StopAndFlush(IntPtr voice) { }
        public FAudioNative.VoiceState GetState(IntPtr voice) { return new FAudioNative.VoiceState(); }

        public void SetVolume(IntPtr voice, float volume)
        {
            lock (_sync) Volumes.Add(volume);
        }

        public void DestroyVoice(IntPtr voice) { }
    }
}
