using System;
using System.Diagnostics;
using System.Threading;

namespace Asher.Patching.Audio
{
    /// <summary>
    /// One prepared/playing stream. Owns the source voice, buffer pool, producer thread and
    /// underrun monitor. Preparation is complete before Start; Stop is idempotent.
    /// </summary>
    public sealed class PlaybackInstance : IDisposable
    {
        private readonly FAudioBackend _backend;
        private readonly AudioStream _stream;
        private readonly PcmBufferQueue _queue;
        private readonly AudioStreamProducer _producer;
        private readonly byte[] _pcmScratch;
        private readonly float _baseVolume;
        private readonly ManualResetEvent _endEvent = new ManualResetEvent(false);
        private readonly ManualResetEvent _preparedEvent = new ManualResetEvent(false);
        private bool _cleanupSafe;
        private IntPtr _voice;
        private Thread _monitor;
        private int _monitorStop;
        private int _cancelled;
        private int _started;
        private int _paused;
        private int _ended;
        private int _stopped;
        private int _disposed;
        private int _submitted;
        private int _completed;
        private int _underruns;
        private int _preparedTarget;
        private string _error;
        private long _startTimestamp;
        private double _firstAudioMs = -1;

        public string CueName { get { return _stream.CueName; } }
        public int BufferCount { get { return _stream.BufferCount; } }
        public int BufferBytes { get { return _stream.BufferBytes; } }
        public int BufferFrames { get { return _stream.BufferFrames; } }
        public long PcmQueueBytes { get { return _queue.PcmCapacityBytes; } }
        public int Submitted { get { return _submitted; } }
        public int Completed { get { return _completed; } }
        public int Underruns { get { return _underruns; } }
        public bool NaturalEnd { get { return _ended == 1; } }
        public bool Started { get { return _started == 1; } }
        public bool Paused { get { return _paused == 1; } }
        public bool IsCancelled { get { return _cancelled == 1; } }
        public bool IsDisposed { get { return _disposed == 1; } }
        public double FirstAudioMs { get { return _firstAudioMs; } }
        public string Error { get { return _error; } }
        public float BaseVolume { get { return _baseVolume; } }
        public bool ProducerAlive { get { return _producer != null && _producer.IsAlive; } }
        public bool MonitorAlive { get { return _monitor != null && _monitor.IsAlive; } }
        public bool VoiceDestroyed { get { return _voice == IntPtr.Zero; } }
        public long ProducerDecodeTicks { get { return _producer.DecodeTicks; } }
        public long ProducerMaxAcquireWaitTicks { get { return _producer.MaxAcquireWaitTicks; } }
        public IPcmSource Source { get { return _stream.Source; } }

        public PlaybackInstance(FAudioBackend backend, IPcmSource source, string cueName, AudioStreamOptions options)
        {
            if (source == null) throw new ArgumentNullException("source");
            _backend = backend;
            int bufferFrames = options.BufferFrames(source.SampleRate, source.FramesPerBlock);
            _stream = new AudioStream
            {
                CueName = cueName,
                Source = source,
                Options = options,
                BufferFrames = bufferFrames,
                BufferBytes = bufferFrames * source.Channels * 2,
                BufferCount = Math.Max(2, options.BufferCount)
            };
            _pcmScratch = new byte[_stream.BufferBytes];
            _baseVolume = options.Volume <= 0f ? 1f : options.Volume;

            var format = FAudioBackend.Pcm16Format(source.SampleRate, source.Channels);
            try
            {
                _voice = backend.CreateSource(format);
                _queue = new PcmBufferQueue(_stream.BufferCount, _stream.BufferBytes, this);
                int totalBuffers = (source.TotalFrames + bufferFrames - 1) / bufferFrames;
                _preparedTarget = source.Loop
                    ? _stream.BufferCount
                    : Math.Min(_stream.BufferCount, Math.Max(1, totalBuffers));
                _producer = new AudioStreamProducer(
                    this, source, _queue, bufferFrames, _pcmScratch);
                _producer.Start();
                if (!_preparedEvent.WaitOne(3000))
                    throw new FAudioException("stream preparation timed out");
                if (_error != null)
                    throw new FAudioException("stream preparation failed: " + _error);
                backend.SetVolume(_voice, _baseVolume);
            }
            catch
            {
                Stop();
                try { source.Dispose(); } catch { }
                throw;
            }
        }

        public bool Submit(BufferSlot slot)
        {
            if (_cancelled == 1)
                return false;
            lock (_backend.Sync)
            {
                if (_cancelled == 1 || _voice == IntPtr.Zero)
                    return false;
                slot.InUse = 1;
                var buffer = new FAudioNative.Buffer
                {
                    Flags = slot.IsLast ? FAudioNative.EndOfStream : 0,
                    AudioBytes = (uint)slot.ValidBytes,
                    pAudioData = slot.Data,
                    PlayBegin = 0,
                    PlayLength = (uint)(slot.ValidBytes / (_stream.Source.Channels * 2)),
                    LoopBegin = 0,
                    LoopLength = 0,
                    LoopCount = 0,
                    pContext = slot.Context
                };
                _backend.Submit(_voice, ref buffer);
                int submitted = Interlocked.Increment(ref _submitted);
                if (submitted >= _preparedTarget)
                    _preparedEvent.Set();
                return true;
            }
        }

        public void OnBufferEnd(BufferSlot slot)
        {
            _queue.Release(slot);
            Interlocked.Increment(ref _completed);
            if (slot.IsLast)
            {
                Interlocked.Exchange(ref _ended, 1);
                _endEvent.Set();
            }
        }

        public void NotifySubmitted(long count)
        {
            // Producer-local counter; instance counts its own submissions in Submit.
        }

        public void ReportProducerFailure(string message)
        {
            _error = message;
            _preparedEvent.Set();
            _endEvent.Set();
        }

        public void Start()
        {
            if (_voice == IntPtr.Zero)
                throw new ObjectDisposedException("PlaybackInstance");
            _backend.Start(_voice);
            Interlocked.Exchange(ref _started, 1);
            Interlocked.Exchange(ref _paused, 0);
            _startTimestamp = Stopwatch.GetTimestamp();
            if (_monitor == null)
            {
                _monitor = new Thread(MonitorLoop);
                _monitor.IsBackground = true;
                _monitor.Name = "AsherUnderrunMonitor";
                _monitor.Start();
            }
        }

        public void Pause()
        {
            if (_voice == IntPtr.Zero) return;
            _backend.Pause(_voice);
            Interlocked.Exchange(ref _paused, 1);
        }

        public void Resume()
        {
            if (_voice == IntPtr.Zero) return;
            _backend.Start(_voice);
            Interlocked.Exchange(ref _paused, 0);
        }

        public void SetVolume(float volume)
        {
            if (_voice != IntPtr.Zero)
                _backend.SetVolume(_voice, volume * _baseVolume);
        }

        public bool WaitForEnd(int milliseconds)
        {
            return _endEvent.WaitOne(milliseconds);
        }

        public bool WaitPrepared(int milliseconds)
        {
            return _preparedEvent.WaitOne(milliseconds);
        }

        private void MonitorLoop()
        {
            while (Interlocked.CompareExchange(ref _monitorStop, 0, 0) == 0)
            {
                Thread.Sleep(50);
                if (_started != 1 || _paused == 1 || _ended == 1 || _cancelled == 1 || _voice == IntPtr.Zero)
                    continue;
                try
                {
                    var state = _backend.GetState(_voice);
                    if (state.SamplesPlayed > 0 && _firstAudioMs < 0 && _startTimestamp != 0)
                    {
                        _firstAudioMs = (Stopwatch.GetTimestamp() - _startTimestamp) * 1000.0 / Stopwatch.Frequency;
                    }
                    if (state.BuffersQueued == 0 && _ended == 0)
                        Interlocked.Increment(ref _underruns);
                }
                catch
                {
                    // monitor is diagnostic only
                }
            }
        }

        public void Stop()
        {
            if (Interlocked.Exchange(ref _stopped, 1) != 0)
                return;
            _cancelled = 1;
            Interlocked.Exchange(ref _monitorStop, 1);
            _endEvent.Set();
            if (_voice != IntPtr.Zero)
            {
                try { _backend.StopAndFlush(_voice); } catch { }
            }
            var producerStopped = _producer == null || _producer.Join(3000);
            var monitorStopped = _monitor == null || _monitor.Join(1000);
            _cleanupSafe = producerStopped && monitorStopped;
            if (!_cleanupSafe)
            {
                // shortcut: keep voice/buffers/source allocated when a thread fails to join within
                // the timeout rather than freeing memory it may still use; revisit if ReadFrames
                // becomes cancellable or cleanup can be retried after thread exit.
                return;
            }

            if (_voice != IntPtr.Zero)
            {
                try { _backend.DestroyVoice(_voice); } catch { }
                _voice = IntPtr.Zero;
            }
            if (_queue != null)
                _queue.Dispose();
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
                return;
            Stop();
            if (!_cleanupSafe)
                return;
            if (_stream != null && _stream.Source != null)
            {
                try { _stream.Source.Dispose(); } catch { }
            }
            _endEvent.Close();
            _preparedEvent.Close();
        }
    }
}


