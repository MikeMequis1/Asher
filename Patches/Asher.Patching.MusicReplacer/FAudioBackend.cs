using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>Minimal voice surface used by playback; allows deterministic tests without audio hardware.</summary>
    public interface IVoiceBackend
    {
        object Sync { get; }
        IntPtr CreateSource(FAudioNative.WaveFormatEx format);
        void Submit(IntPtr voice, ref FAudioNative.Buffer buffer);
        void Start(IntPtr voice);
        void Pause(IntPtr voice);
        void StopAndFlush(IntPtr voice);
        FAudioNative.VoiceState GetState(IntPtr voice);
        void SetVolume(IntPtr voice, float volume);
        void DestroyVoice(IntPtr voice);
    }

    /// <summary>
    /// FAudio engine/mastering-voice owner and source-voice factory. Callbacks are static and
    /// shared; per-buffer context is a GCHandle to a BufferSlot owned by a PlaybackInstance.
    /// </summary>
    public sealed class FAudioBackend : IVoiceBackend, IDisposable
    {
        private readonly object _sync = new object();
        private IntPtr _audio;
        private IntPtr _mastering;
        private bool _disposed;

        private static IntPtr _callbackPtr;
        private static readonly FAudioNative.OnBufferEndDelegate BufferEndDelegate = OnBufferEnd;
        private static readonly FAudioNative.OnVoiceErrorDelegate VoiceErrorDelegate = OnVoiceError;
        private static int _voiceErrors;
        private static uint _lastVoiceError;

        public uint DeviceCount { get; private set; }
        public object Sync { get { return _sync; } }
        public static int VoiceErrors { get { return _voiceErrors; } }
        public static uint LastVoiceError { get { return _lastVoiceError; } }

        static FAudioBackend()
        {
            var callback = new FAudioNative.VoiceCallback
            {
                OnBufferEnd = Marshal.GetFunctionPointerForDelegate(BufferEndDelegate),
                OnVoiceError = Marshal.GetFunctionPointerForDelegate(VoiceErrorDelegate)
            };
            _callbackPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(FAudioNative.VoiceCallback)));
            Marshal.StructureToPtr(callback, _callbackPtr, false);
        }

        public FAudioBackend(uint deviceIndex)
        {
            uint hr = FAudioNative.FAudioCreate(out _audio, 0, FAudioNative.DefaultProcessor);
            if (hr != 0)
                throw new FAudioException("FAudioCreate failed: " + FAudioNative.Error(hr));

            uint count;
            hr = FAudioNative.GetDeviceCount(_audio, out count);
            if (hr != 0)
            {
                Shutdown();
                throw new FAudioException("GetDeviceCount failed: " + FAudioNative.Error(hr));
            }
            DeviceCount = count;

            hr = FAudioNative.CreateMasteringVoice(
                _audio, out _mastering,
                FAudioNative.DefaultChannels, FAudioNative.DefaultSampleRate,
                0, deviceIndex, IntPtr.Zero);
            if (hr != 0)
            {
                Shutdown();
                throw new FAudioException(
                    "CreateMasteringVoice failed (device " + deviceIndex + "): " + FAudioNative.Error(hr));
            }
        }

        public static FAudioNative.WaveFormatEx Pcm16Format(int sampleRate, int channels)
        {
            return new FAudioNative.WaveFormatEx
            {
                wFormatTag = 1,
                nChannels = (ushort)channels,
                nSamplesPerSec = (uint)sampleRate,
                nAvgBytesPerSec = (uint)(sampleRate * channels * 2),
                nBlockAlign = (ushort)(channels * 2),
                wBitsPerSample = 16,
                cbSize = 0
            };
        }

        public IntPtr CreateSource(FAudioNative.WaveFormatEx format)
        {
            lock (_sync)
            {
                RequireNotDisposed();
                IntPtr voice;
                uint hr = FAudioNative.CreateSourceVoice(
                    _audio, out voice, ref format, 0, 2.0f, _callbackPtr, IntPtr.Zero, IntPtr.Zero);
                if (hr != 0)
                    throw new FAudioException("CreateSourceVoice failed: " + FAudioNative.Error(hr));
                return voice;
            }
        }

        public void Submit(IntPtr voice, ref FAudioNative.Buffer buffer)
        {
            lock (_sync)
            {
                uint hr = FAudioNative.SubmitSourceBuffer(voice, ref buffer, IntPtr.Zero);
                if (hr != 0)
                    throw new FAudioException("SubmitSourceBuffer failed: " + FAudioNative.Error(hr));
            }
        }

        public void Start(IntPtr voice)
        {
            lock (_sync)
            {
                uint hr = FAudioNative.Start(voice, 0, FAudioNative.CommitNow);
                if (hr != 0)
                    throw new FAudioException("SourceVoice Start failed: " + FAudioNative.Error(hr));
            }
        }

        public void Pause(IntPtr voice)
        {
            lock (_sync)
            {
                uint hr = FAudioNative.Stop(voice, 0, FAudioNative.CommitNow);
                if (hr != 0)
                    throw new FAudioException("SourceVoice Stop (pause) failed: " + FAudioNative.Error(hr));
            }
        }

        public void StopAndFlush(IntPtr voice)
        {
            lock (_sync)
            {
                FAudioNative.Stop(voice, 0, FAudioNative.CommitNow);
                FAudioNative.FlushSourceBuffers(voice);
            }
        }

        public FAudioNative.VoiceState GetState(IntPtr voice)
        {
            FAudioNative.VoiceState state;
            lock (_sync)
                FAudioNative.GetState(voice, out state, 0);
            return state;
        }

        public static float NormalizeVolume(float volume)
        {
            if (float.IsNaN(volume) || volume <= 0f)
                return 0f;
            if (float.IsPositiveInfinity(volume) || volume > FAudioNative.MaxVolumeLevel)
                return FAudioNative.MaxVolumeLevel;
            return volume;
        }

        public void SetVolume(IntPtr voice, float volume)
        {
            lock (_sync)
            {
                RequireNotDisposed();
                FAudioNative.SetVolume(voice, NormalizeVolume(volume), FAudioNative.CommitNow);
            }
        }

        public void DestroyVoice(IntPtr voice)
        {
            if (voice == IntPtr.Zero) return;
            lock (_sync)
                FAudioNative.DestroyVoice(voice);
        }

        private static void OnBufferEnd(IntPtr callback, IntPtr context)
        {
            try
            {
                var handle = GCHandle.FromIntPtr(context);
                var slot = handle.Target as BufferSlot;
                if (slot != null && slot.Owner != null)
                    slot.Owner.OnBufferEnd(slot);
            }
            catch
            {
                // Audio callbacks must never throw into native code.
            }
        }

        private static void OnVoiceError(IntPtr callback, IntPtr context, uint error)
        {
            Interlocked.Increment(ref _voiceErrors);
            _lastVoiceError = error;
        }

        private void RequireNotDisposed()
        {
            if (_disposed || _audio == IntPtr.Zero)
                throw new ObjectDisposedException("FAudioBackend");
        }

        private void Shutdown()
        {
            if (_mastering != IntPtr.Zero)
            {
                FAudioNative.DestroyVoice(_mastering);
                _mastering = IntPtr.Zero;
            }
            if (_audio != IntPtr.Zero)
            {
                FAudioNative.Release(_audio);
                _audio = IntPtr.Zero;
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
                Shutdown();
            }
        }
    }
}


