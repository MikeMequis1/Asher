using System;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>Owns FAudio and the active PCM stream. Preparation never disturbs the active stream.</summary>
    public sealed class MusicReplacerLifecycleController : IDisposable
    {
        private readonly MusicReplacerConfig _config;
        private MusicReplacerStreamController _controller;
        private bool _disposed;

        public MusicReplacerCueResolver Cues { get; private set; }
        public FAudioBackend Backend { get; private set; }
        public bool HasActive { get { return _controller != null && _controller.Current != null; } }
        public PlaybackInstance Current { get { return _controller == null ? null : _controller.Current; } }

        public MusicReplacerLifecycleController(MusicReplacerConfig config)
        {
            _config = config;
        }

        public void Initialize()
        {
            string nativeError;
            if (!NativeLoader.Ensure(_config.NativePath, out nativeError))
                throw new FAudioException(nativeError);
            Backend = new FAudioBackend(0);
            _controller = new MusicReplacerStreamController(Backend);
            Cues = new MusicReplacerCueResolver(_config);
        }

        public PlaybackInstance Prepare(string cueName, string assetPath, float gain)
        {
            var source = PcmSourceFactory.Open(assetPath, true);
            var options = new AudioStreamOptions
            {
                BufferMilliseconds = 250,
                BufferCount = 4,
                Loop = true,
                Volume = gain <= 0f ? 1f : gain
            };
            try
            {
                return _controller.Prepare(source, cueName, options);
            }
            catch
            {
                // PlaybackInstance owns the source from its constructor; Dispose is idempotent,
                // so the caller can safely release it when construction never completed.
                try { source.Dispose(); } catch { }
                throw;
            }
        }

        public void Activate(PlaybackInstance instance) { _controller.Activate(instance); }
        public void SetVolume(float volume) { _controller.SetVolume(volume); }
        public void Stop() { _controller.StopCurrent(); }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_controller != null) { _controller.Dispose(); _controller = null; }
            if (Backend != null) { Backend.Dispose(); Backend = null; }
        }
    }

    /// <summary>Single active PCM stream; activation releases the previous one after the new one starts.</summary>
    public sealed class MusicReplacerStreamController : IDisposable
    {
        private readonly IVoiceBackend _backend;
        private PlaybackInstance _current;
        private bool _disposed;

        public MusicReplacerStreamController(IVoiceBackend backend) { _backend = backend; }
        public PlaybackInstance Current { get { return _current; } }

        public PlaybackInstance Prepare(IPcmSource source, string cueName, AudioStreamOptions options)
        {
            if (_disposed) throw new ObjectDisposedException("MusicReplacerStreamController");
            return new PlaybackInstance(_backend, source, cueName, options);
        }

        public void Activate(PlaybackInstance instance)
        {
            if (instance == null) throw new ArgumentNullException("instance");
            if (_disposed) throw new ObjectDisposedException("MusicReplacerStreamController");
            try { instance.Start(); }
            catch { instance.Dispose(); throw; }
            PlaybackInstance old = _current;
            _current = instance;
            if (old != null && !ReferenceEquals(old, instance)) old.Dispose();
        }

        public void SetVolume(float volume) { if (_current != null) _current.SetVolume(volume); }
        public void StopCurrent() { if (_current != null) { _current.Stop(); _current.Dispose(); _current = null; } }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            StopCurrent();
        }
    }
}
