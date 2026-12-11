using System;
using System.Collections.Generic;

namespace Asher.ContentPatcher.SongPoc
{
    public interface ISongHandle : IDisposable
    {
        object Value { get; }
        ISongMetadata Metadata { get; }
    }

    public interface ISongFactory
    {
        ISongHandle Create(string path);
    }

    /// <summary>
    /// Read-only view of the game's global MediaPlayer, used only to avoid disposing a Song that is
    /// still playing. The PoC never calls Play/Stop/Pause/Resume.
    /// </summary>
    public interface ISongPlayback
    {
        bool IsActive(object song);
        bool IsPlaying { get; }
    }

    public enum SongServeStatus
    {
        ServedNew,
        ServedCached,
        Invalid,
        Failed
    }

    public sealed class SongServeResult
    {
        private SongServeResult(SongServeStatus status, string? error)
        {
            Status = status;
            Error = error;
        }

        public SongServeStatus Status { get; }
        public string? Error { get; }
        public bool Served => Status == SongServeStatus.ServedNew
                              || Status == SongServeStatus.ServedCached;

        public static SongServeResult ServedNew() => new SongServeResult(SongServeStatus.ServedNew, null);
        public static SongServeResult ServedCached() => new SongServeResult(SongServeStatus.ServedCached, null);
        public static SongServeResult Invalid(string? error) => new SongServeResult(SongServeStatus.Invalid, error);
        public static SongServeResult Failed(string? error) => new SongServeResult(SongServeStatus.Failed, error);
    }

    /// <summary>
    /// Per-manager Song cache and ownership. Disposal is deferred while the replacement is the
    /// active MediaPlayer song, so the game can stop playback first.
    /// </summary>
    public sealed class SongReplacementSession : IDisposable
    {
        private readonly Dictionary<string, ISongHandle> _cache =
            new Dictionary<string, ISongHandle>(StringComparer.OrdinalIgnoreCase);
        private readonly object _sync = new object();

        public int Count
        {
            get { lock (_sync) return _cache.Count; }
        }

        public SongServeResult TryServe(
            SongReplacementPlan? plan,
            ISongFactory? factory,
            out object? value)
        {
            value = null;

            if (plan == null || !plan.Enabled)
                return SongServeResult.Failed("replacement is disabled");

            if (plan.Type != SongReplacementType.Song)
                return SongServeResult.Failed("not a Song replacement");

            if (factory == null)
                return SongServeResult.Failed("song factory is missing");

            lock (_sync)
            {
                if (_cache.TryGetValue(plan.Target, out var cached))
                {
                    value = cached.Value;
                    return SongServeResult.ServedCached();
                }

                ISongHandle? handle = null;
                try
                {
                    handle = factory.Create(plan.FullPath);
                }
                catch (Exception ex)
                {
                    return SongServeResult.Failed("song load failed: " + ex.Message);
                }

                if (handle == null)
                    return SongServeResult.Failed("song factory returned null");

                var validation = SongContractValidator.Validate(handle.Metadata);
                if (!validation.IsValid)
                {
                    try { handle.Dispose(); } catch { }
                    return SongServeResult.Invalid(validation.Error);
                }

                _cache[plan.Target] = handle;
                value = handle.Value;
                return SongServeResult.ServedNew();
            }
        }

        /// <summary>
        /// Disposes cached replacements that are not the active MediaPlayer song. Active/playing
        /// replacements stay cached so a later Unload (or the final force Dispose) can release them.
        /// </summary>
        public void Unload(
            Action<Exception>? onDisposeError = null,
            ISongPlayback? playback = null,
            Action<string>? log = null)
        {
            lock (_sync)
            {
                var keys = new List<string>(_cache.Keys);
                foreach (var key in keys)
                {
                    var handle = _cache[key];
                    if (playback != null && playback.IsPlaying && playback.IsActive(handle.Value))
                    {
                        log?.Invoke("deferred dispose: song is still active (" + key + ")");
                        continue;
                    }

                    try
                    {
                        handle.Dispose();
                        _cache.Remove(key);
                    }
                    catch (Exception ex)
                    {
                        onDisposeError?.Invoke(ex);
                    }
                }
            }
        }

        /// <summary>Forces disposal of every cached replacement (used at process shutdown).</summary>
        public void Dispose()
        {
            lock (_sync)
            {
                foreach (var handle in _cache.Values)
                {
                    try { handle.Dispose(); } catch { }
                }
                _cache.Clear();
            }
        }
    }
}
