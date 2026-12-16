using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>One reusable PCM buffer plus its unmanaged lifetime and callback identity.</summary>
    public sealed class BufferSlot : IDisposable
    {
        public int Index;
        public IntPtr Data;
        public int CapacityBytes;
        public int ValidBytes;
        public bool IsLast;
        public int InUse;
        public PlaybackInstance Owner;
        public GCHandle Handle;
        public IntPtr Context;

        public void Allocate(int bytes)
        {
            CapacityBytes = bytes;
            Data = Marshal.AllocHGlobal(bytes);
            Handle = GCHandle.Alloc(this);
            Context = GCHandle.ToIntPtr(Handle);
        }

        public void Dispose()
        {
            if (Data != IntPtr.Zero)
            {
                Marshal.FreeHGlobal(Data);
                Data = IntPtr.Zero;
            }
            if (Handle.IsAllocated)
                Handle.Free();
        }
    }

    /// <summary>
    /// Bounded pool of PCM buffers. The audio thread only marks a slot free and releases a
    /// semaphore; the producer blocks on Acquire when the pool is exhausted.
    /// </summary>
    public sealed class PcmBufferQueue : IDisposable
    {
        private readonly BufferSlot[] _slots;
        private readonly Queue<BufferSlot> _freeSlots;
        private readonly Semaphore _free;
        private readonly object _sync = new object();
        private bool _disposed;

        public int Count { get { return _slots.Length; } }
        public int BufferBytes { get; private set; }
        public long PcmCapacityBytes { get { return (long)BufferBytes * _slots.Length; } }
        public long Released { get; private set; }

        public PcmBufferQueue(int count, int bufferBytes, PlaybackInstance owner)
        {
            if (count <= 0 || bufferBytes <= 0)
                throw new ArgumentException("invalid buffer pool size");
            BufferBytes = bufferBytes;
            _slots = new BufferSlot[count];
            _freeSlots = new Queue<BufferSlot>(count);
            _free = new Semaphore(count, count);
            for (int i = 0; i < count; i++)
            {
                var slot = new BufferSlot { Index = i, Owner = owner };
                slot.Allocate(bufferBytes);
                _slots[i] = slot;
                _freeSlots.Enqueue(slot);
            }
        }

        public BufferSlot Acquire(int timeoutMilliseconds)
        {
            if (_disposed)
                return null;
            if (!_free.WaitOne(timeoutMilliseconds))
                return null;
            lock (_sync)
            {
                if (_freeSlots.Count == 0)
                {
                    _free.Release();
                    return null;
                }
                return _freeSlots.Dequeue();
            }
        }

        public void Release(BufferSlot slot)
        {
            if (slot == null)
                return;
            if (Interlocked.Exchange(ref slot.InUse, 0) != 1)
                return;
            lock (_sync)
            {
                if (_disposed)
                    return;
                _freeSlots.Enqueue(slot);
                Released++;
                _free.Release();
            }
        }

        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed) return;
                _disposed = true;
            }
            try { _free.Dispose(); } catch { }
            foreach (var slot in _slots)
                slot.Dispose();
        }
    }
}


