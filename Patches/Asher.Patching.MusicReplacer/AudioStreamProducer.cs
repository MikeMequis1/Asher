using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>
    /// Producer thread: reads the next compressed block range, decodes it into a pooled buffer and
    /// submits it to the source voice. It never runs on the audio callback thread.
    /// </summary>
    public sealed class AudioStreamProducer
    {
        private readonly PlaybackInstance _instance;
        private readonly IPcmSource _source;
        private readonly PcmBufferQueue _queue;
        private readonly int _bufferFrames;
        private readonly byte[] _pcmScratch;
        private Thread _thread;

        public long DecodeTicks;
        public long MaxAcquireWaitTicks;
        public long Submitted;
        public bool Failed { get; private set; }
        public string Failure { get; private set; }

        public AudioStreamProducer(
            PlaybackInstance instance, IPcmSource source, PcmBufferQueue queue,
            int bufferFrames, byte[] pcmScratch)
        {
            _instance = instance;
            _source = source;
            _queue = queue;
            _bufferFrames = bufferFrames;
            _pcmScratch = pcmScratch;
        }

        public void Start()
        {
            _thread = new Thread(Run);
            _thread.IsBackground = true;
            _thread.Name = "AsherPcmProducer";
            _thread.Start();
        }

        public bool Join(int milliseconds)
        {
            return _thread == null || _thread.Join(milliseconds);
        }

        public bool IsAlive { get { return _thread != null && _thread.IsAlive; } }

        private void Run()
        {
            try
            {
                while (!_instance.IsCancelled)
                {
                    long waitStart = Stopwatch.GetTimestamp();
                    BufferSlot slot = _queue.Acquire(100);
                    long waited = Stopwatch.GetTimestamp() - waitStart;
                    if (waited > MaxAcquireWaitTicks)
                        MaxAcquireWaitTicks = waited;
                    if (slot == null)
                        continue;
                    if (_instance.IsCancelled)
                    {
                        _queue.Release(slot);
                        break;
                    }

                    long decodeStart = Stopwatch.GetTimestamp();
                    int frames = _source.ReadFrames(_pcmScratch, _bufferFrames);
                    DecodeTicks += Stopwatch.GetTimestamp() - decodeStart;
                    if (frames <= 0)
                    {
                        _queue.Release(slot);
                        break;
                    }

                    Marshal.Copy(_pcmScratch, 0, slot.Data, frames * _source.Channels * 2);
                    slot.ValidBytes = frames * _source.Channels * 2;
                    slot.IsLast = !_source.Loop && _source.Ended;

                    if (!_instance.Submit(slot))
                    {
                        _queue.Release(slot);
                        break;
                    }
                    Submitted++;
                    _instance.NotifySubmitted(Submitted);

                    if (slot.IsLast)
                        break;
                }
            }
            catch (Exception ex)
            {
                Failed = true;
                Failure = ex.GetType().Name + ": " + ex.Message;
                _instance.ReportProducerFailure(Failure);
            }
            finally
            {
                var threadOwned = _source as IThreadOwnedPcmSource;
                if (threadOwned != null)
                    threadOwned.ReleaseReaderOnOwnerThread();
            }
        }
    }
}



