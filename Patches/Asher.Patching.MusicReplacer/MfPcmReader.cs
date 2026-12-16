using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace Asher.Patching.MusicReplacer
{
    internal interface IThreadOwnedPcmSource
    {
        void ReleaseReaderOnOwnerThread();
    }

    /// <summary>
    /// Streaming PCM16 source over Windows Media Foundation. Used for compressed formats and
    /// WAV variants outside the strict PCM16 reader; decoded float samples are converted to
    /// signed 16-bit little-endian PCM for the existing FAudio pipeline.
    /// </summary>
    public sealed class MfPcmReader : IPcmSource, IThreadOwnedPcmSource
    {
        private readonly string _path;
        private readonly bool _loop;
        private MediaFoundationNative.IMFSourceReader _reader;
        private byte[] _floatScratch = new byte[0];
        private byte[] _pendingPcm = new byte[0];
        private int _pendingOffset;
        private int _pendingLength;
        private bool _decodedSinceOpen;
        private bool _ended;
        private bool _disposed;
        private int _readerThreadId;

        public string Path { get { return _path; } }
        public int Channels { get; private set; }
        public int SampleRate { get; private set; }
        public int TotalFrames { get { return int.MaxValue; } }
        public int FramesPerBlock { get { return 1; } }
        public bool Loop { get { return _loop; } }
        public bool Ended
        {
            get { return !_loop && _ended && _pendingOffset >= _pendingLength; }
        }

        private MfPcmReader(string path, bool loop, int channels, int sampleRate)
        {
            _path = path;
            _loop = loop;
            Channels = channels;
            SampleRate = sampleRate;
        }

        public static MfPcmReader Open(string path, bool loop)
        {
            if (!File.Exists(path))
                throw new MusicAssetException("asset not found: " + path);

            MediaFoundationNative.EnsureInitialized();
            MediaFoundationNative.IMFSourceReader probe = null;
            try
            {
                int channels, sampleRate;
                probe = OpenReader(path, out channels, out sampleRate);
                return new MfPcmReader(path, loop, channels, sampleRate);
            }
            catch (MusicAssetException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new MusicAssetException("could not open audio with Media Foundation: " + ex.Message);
            }
            finally
            {
                MediaFoundationNative.Release(probe);
            }
        }

        private void EnsureReader()
        {
            if (_reader != null)
                return;
            int channels, sampleRate;
            // IMFSourceReader is apartment-bound; create it on the producer thread that will
            // call ReadSample. Opening a second reader there after the Open() probe avoids
            // cross-apartment InvalidCastException failures for non-PCM16 formats.
            _reader = OpenReader(_path, out channels, out sampleRate);
            if (channels != Channels || sampleRate != SampleRate)
            {
                MediaFoundationNative.Release(_reader);
                _reader = null;
                throw new MusicAssetException("audio stream format changed after open: " + _path);
            }
            _readerThreadId = Thread.CurrentThread.ManagedThreadId;
        }

        public void ReleaseReaderOnOwnerThread()
        {
            if (_reader == null || _readerThreadId != Thread.CurrentThread.ManagedThreadId)
                return;
            MediaFoundationNative.Release(_reader);
            _reader = null;
        }

        private static MediaFoundationNative.IMFSourceReader OpenReader(
            string path, out int channels, out int sampleRate)
        {
            var reader = MediaFoundationNative.CreateSourceReader(System.IO.Path.GetFullPath(path));
            try
            {
                MediaFoundationNative.ConfigureFloatOutput(reader, out channels, out sampleRate);
                return reader;
            }
            catch
            {
                MediaFoundationNative.Release(reader);
                throw;
            }
        }

        public int ReadFrames(byte[] pcm, int frameCount)
        {
            if (_disposed) throw new ObjectDisposedException("MfPcmReader");
            if (pcm == null) throw new ArgumentNullException("pcm");
            if (frameCount <= 0) return 0;

            EnsureReader();
            int frameBytes = Channels * 2;
            if (pcm.Length < frameCount * frameBytes)
                throw new ArgumentException("destination buffer too small");

            int writtenFrames = 0;
            while (writtenFrames < frameCount)
            {
                if (_pendingOffset >= _pendingLength)
                {
                    _pendingOffset = 0;
                    _pendingLength = 0;
                    if (!FillPending())
                        break;
                }

                int availableFrames = (_pendingLength - _pendingOffset) / frameBytes;
                int takeFrames = Math.Min(frameCount - writtenFrames, availableFrames);
                if (takeFrames <= 0) break;
                int copyBytes = takeFrames * frameBytes;
                Buffer.BlockCopy(_pendingPcm, _pendingOffset, pcm, writtenFrames * frameBytes, copyBytes);
                _pendingOffset += copyBytes;
                writtenFrames += takeFrames;
            }
            return writtenFrames;
        }

        private bool FillPending()
        {
            if (_ended || _disposed) return false;
            int emptyReads = 0;
            while (!_disposed)
            {
                int hr = _reader.ReadSample(
                    MediaFoundationNative.FirstAudioStream, 0,
                    out _, out uint flags, out _,
                    out MediaFoundationNative.IMFSample sample);

                if (hr < 0)
                    throw new MusicAssetException(
                        "Media Foundation decode failed (" + MediaFoundationNative.HResult(hr) + "): " + _path);

                try
                {
                    if ((flags & MediaFoundationNative.ErrorFlag) != 0)
                        throw new MusicAssetException("Media Foundation reported a decode error: " + _path);

                    if (sample != null)
                    {
                        int frames = DecodeSample(sample);
                        emptyReads = 0;
                        if (frames > 0)
                        {
                            _decodedSinceOpen = true;
                            return true;
                        }
                    }
                }
                finally
                {
                    MediaFoundationNative.Release(sample);
                }

                if ((flags & MediaFoundationNative.EndOfStreamFlag) != 0)
                {
                    if (!_loop)
                    {
                        _ended = true;
                        return false;
                    }
                    if (!_decodedSinceOpen)
                        throw new MusicAssetException("no audio frames decoded: " + _path);
                    ReopenReader();
                    continue;
                }

                if (sample == null)
                {
                    emptyReads++;
                    if (emptyReads > 10000)
                        throw new MusicAssetException("Media Foundation returned no audio samples: " + _path);
                }
            }
            return false;
        }

        private int DecodeSample(MediaFoundationNative.IMFSample sample)
        {
            MediaFoundationNative.IMFMediaBuffer buffer = null;
            try
            {
                int hr = sample.ConvertToContiguousBuffer(out buffer);
                if (hr < 0)
                    throw new MusicAssetException(
                        "Media Foundation sample conversion failed (" + MediaFoundationNative.HResult(hr) + ")");

                IntPtr data;
                uint maxLength, currentLength;
                hr = buffer.Lock(out data, out maxLength, out currentLength);
                if (hr < 0)
                    throw new MusicAssetException(
                        "Media Foundation buffer lock failed (" + MediaFoundationNative.HResult(hr) + ")");

                try
                {
                    if (currentLength == 0) return 0;
                    if (_floatScratch.Length < (int)currentLength)
                        _floatScratch = new byte[(int)currentLength];
                    Marshal.Copy(data, _floatScratch, 0, (int)currentLength);
                }
                finally
                {
                    buffer.Unlock();
                }

                int bytesPerFrame = 4 * Channels;
                int frames = (int)currentLength / bytesPerFrame;
                if (frames <= 0) return 0;

                int pcmBytes = frames * Channels * 2;
                if (_pendingPcm.Length < pcmBytes)
                    _pendingPcm = new byte[Math.Max(pcmBytes, _pendingPcm.Length * 2)];

                int src = 0;
                int dst = 0;
                for (int i = 0; i < frames * Channels; i++)
                {
                    float value = BitConverter.ToSingle(_floatScratch, src);
                    src += 4;
                    if (float.IsNaN(value)) value = 0f;
                    if (value > 1f) value = 1f;
                    else if (value < -1f) value = -1f;
                    int pcm = (int)(value * 32767f);
                    if (pcm > 32767) pcm = 32767;
                    else if (pcm < -32768) pcm = -32768;
                    _pendingPcm[dst++] = (byte)(pcm & 0xFF);
                    _pendingPcm[dst++] = (byte)((pcm >> 8) & 0xFF);
                }

                _pendingOffset = 0;
                _pendingLength = pcmBytes;
                return frames;
            }
            finally
            {
                MediaFoundationNative.Release(buffer);
            }
        }

        private void ReopenReader()
        {
            MediaFoundationNative.Release(_reader);
            _reader = null;
            int channels, sampleRate;
            _reader = OpenReader(_path, out channels, out sampleRate);
            if (channels != Channels || sampleRate != SampleRate)
            {
                MediaFoundationNative.Release(_reader);
                _reader = null;
                throw new MusicAssetException("audio stream format changed while looping: " + _path);
            }
            _readerThreadId = Thread.CurrentThread.ManagedThreadId;
            _decodedSinceOpen = false;
            _pendingOffset = 0;
            _pendingLength = 0;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            MediaFoundationNative.Release(_reader);
            _reader = null;
        }
    }
}
