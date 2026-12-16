using System;
using System.IO;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>Streaming PCM16 WAV reader. Reads only the frames requested for the next buffer.</summary>
    public sealed class WavPcmReader : IPcmSource, IDisposable
    {
        private readonly FileStream _stream;
        private readonly int _dataOffset;
        private readonly int _dataBytes;
        private readonly int _blockAlign;
        private int _framePosition;
        private bool _disposed;

        public string Path { get; private set; }
        public int Channels { get; private set; }
        public int SampleRate { get; private set; }
        public int TotalFrames { get; private set; }
        public int FramesPerBlock { get { return 1; } }
        public bool Loop { get; private set; }
        public bool Ended { get { return !Loop && _framePosition >= TotalFrames; } }

        private WavPcmReader(string path, FileStream stream, int channels, int sampleRate,
            int dataOffset, int dataBytes, int blockAlign, bool loop)
        {
            Path = path;
            _stream = stream;
            Channels = channels;
            SampleRate = sampleRate;
            _dataOffset = dataOffset;
            _dataBytes = dataBytes;
            _blockAlign = blockAlign;
            Loop = loop;
            TotalFrames = dataBytes / blockAlign;
        }

        public static WavPcmReader Open(string path, bool loop)
        {
            if (!File.Exists(path))
                throw new MusicAssetException("asset not found: " + path);

            var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                if (stream.Length < 44)
                    throw new MusicAssetException("WAV too small: " + path);
                var header = new byte[12];
                ReadExact(stream, header, 12);
                if (header[0] != 'R' || header[1] != 'I' || header[2] != 'F' || header[3] != 'F' ||
                    header[8] != 'W' || header[9] != 'A' || header[10] != 'V' || header[11] != 'E')
                    throw new MusicAssetException("not a RIFF/WAVE file: " + path);

                int channels = 0, sampleRate = 0, blockAlign = 0, bits = 0;
                int dataOffset = -1, dataBytes = 0;
                long position = 12;
                while (position + 8 <= stream.Length)
                {
                    stream.Position = position;
                    var chunk = new byte[8];
                    ReadExact(stream, chunk, 8);
                    string id = new string(new[] { (char)chunk[0], (char)chunk[1], (char)chunk[2], (char)chunk[3] });
                    uint size = BitConverter.ToUInt32(chunk, 4);
                    long body = position + 8;
                    if (id == "fmt ")
                    {
                        if (size < 16 || body + size > stream.Length)
                            throw new MusicAssetException("invalid fmt chunk: " + path);
                        var fmt = new byte[16];
                        ReadExact(stream, fmt, 16);
                        ushort format = BitConverter.ToUInt16(fmt, 0);
                        channels = BitConverter.ToUInt16(fmt, 2);
                        sampleRate = BitConverter.ToInt32(fmt, 4);
                        blockAlign = BitConverter.ToUInt16(fmt, 12);
                        bits = BitConverter.ToUInt16(fmt, 14);
                        if (format != 1)
                            throw new MusicAssetException("only PCM WAV is supported (format " + format + "): " + path);
                        if (channels != 1 && channels != 2)
                            throw new MusicAssetException("only mono/stereo WAV is supported: " + path);
                        if (bits != 16)
                            throw new MusicAssetException("only PCM16 WAV is supported: " + path);
                        if (sampleRate < 8000 || sampleRate > 192000)
                            throw new MusicAssetException("implausible sample rate: " + path);
                        if (blockAlign != channels * 2)
                            throw new MusicAssetException("invalid block alignment: " + path);
                    }
                    else if (id == "data")
                    {
                        if (size == 0 || body + size > stream.Length)
                            throw new MusicAssetException("invalid data chunk: " + path);
                        dataOffset = (int)body;
                        dataBytes = (int)size;
                        break;
                    }
                    position = body + size + (size & 1);
                }

                if (dataOffset < 0 || channels == 0)
                    throw new MusicAssetException("missing fmt/data chunk: " + path);
                if (dataBytes % blockAlign != 0)
                    dataBytes -= dataBytes % blockAlign;
                if (dataBytes <= 0)
                    throw new MusicAssetException("empty WAV data: " + path);

                return new WavPcmReader(path, stream, channels, sampleRate, dataOffset, dataBytes, blockAlign, loop);
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public int ReadFrames(byte[] pcm, int frameCount)
        {
            if (_disposed) throw new ObjectDisposedException("WavPcmReader");
            if (pcm == null) throw new ArgumentNullException("pcm");
            if (frameCount <= 0) return 0;
            int frameBytes = _blockAlign;
            if (pcm.Length < frameCount * frameBytes)
                throw new ArgumentException("destination buffer too small");

            int written = 0;
            while (written < frameCount)
            {
                if (_framePosition >= TotalFrames)
                {
                    if (!Loop) break;
                    _framePosition = 0;
                }
                int remaining = TotalFrames - _framePosition;
                int count = Math.Min(frameCount - written, remaining);
                _stream.Position = _dataOffset + (long)_framePosition * frameBytes;
                int bytes = count * frameBytes;
                int read = 0;
                while (read < bytes)
                {
                    int n = _stream.Read(pcm, written * frameBytes + read, bytes - read);
                    if (n <= 0) break;
                    read += n;
                }
                if (read <= 0) break;
                if (read % frameBytes != 0)
                {
                    read -= read % frameBytes;
                    if (read <= 0) break;
                }
                _framePosition += read / frameBytes;
                written += read / frameBytes;
            }
            return written;
        }

        private static void ReadExact(Stream stream, byte[] buffer, int count)
        {
            int read = 0;
            while (read < count)
            {
                int n = stream.Read(buffer, read, count - read);
                if (n <= 0) throw new EndOfStreamException("truncated WAV");
                read += n;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _stream.Dispose();
        }
    }

    public sealed class MusicAssetException : Exception
    {
        public MusicAssetException(string message) : base(message) { }
    }
}
