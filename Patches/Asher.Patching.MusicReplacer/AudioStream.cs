using System;

namespace Asher.Patching.MusicReplacer
{
    public sealed class AudioStreamOptions
    {
        public int BufferMilliseconds = 250;
        public int BufferCount = 4;
        public bool Loop;
        public float Volume = 1f;

        public int BufferFrames(int sampleRate, int framesPerBlock)
        {
            int wanted = Math.Max(1, BufferMilliseconds) * sampleRate / 1000;
            return ((wanted + framesPerBlock - 1) / framesPerBlock) * framesPerBlock;
        }
    }

    public interface IPcmSource : IDisposable
    {
        int Channels { get; }
        int SampleRate { get; }
        int TotalFrames { get; }
        int FramesPerBlock { get; }
        bool Loop { get; }
        bool Ended { get; }
        int ReadFrames(byte[] pcm, int frameCount);
    }

    public sealed class AudioStream
    {
        public string CueName;
        public IPcmSource Source;
        public AudioStreamOptions Options;
        public int BufferFrames;
        public int BufferBytes;
        public int BufferCount;
    }
}
