using System;
using System.Collections.Generic;

namespace Asher.Patching.ContentPatcher
{
    internal enum ReplacementServeStatus
    {
        NotUsable,
        ServedNew,
        ServedCached,
        TypeConflict
    }

    /// <summary>
    /// Framework-agnostic serving/cache/ownership state for one PatchedContentManager. The XNA
    /// manager owns an instance and delegates Load/Unload here, so unit tests exercise the same
    /// production logic (the XNA integration itself still requires runtime validation).
    /// Operational logging is deduplicated per session and reset on Unload.
    /// </summary>
    internal sealed class ReplacementSession
    {
        private readonly ReplacementCache _cache = new ReplacementCache();
        private readonly ReplacementOwnership _ownership = new ReplacementOwnership();
        private readonly HashSet<string> _loggedRequests = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _loggedServes = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _loggedCacheHits = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _loggedFailures = new HashSet<string>(StringComparer.Ordinal);

        public int CacheCount => _cache.Count;

        public int OwnedCount => _ownership.Count;

        public ReplacementServeStatus TryServe<T>(
            string assetName,
            string filePath,
            Func<object?> factory,
            Action<string> info,
            Action<string> warning,
            Action<string> error,
            out T value,
            out object? conflict)
        {
            value = default!;
            conflict = null;

            var key = assetName + "|" + typeof(T).FullName;

            if (_loggedRequests.Add(key))
                info($"[ContentPatcher] Requested '{key}' -> '{filePath}'");

            if (_cache.TryGet<T>(assetName, out var cached, out var conflicting))
            {
                if (_loggedCacheHits.Add(key))
                    info($"[ContentPatcher] Served '{key}' from '{filePath}' (cached)");

                value = cached;
                return ReplacementServeStatus.ServedCached;
            }

            if (conflicting != null)
            {
                error(
                    $"[ContentPatcher] Cached replacement for '{assetName}' is " +
                    $"'{conflicting.GetType().FullName}' but '{typeof(T).FullName}' was requested; " +
                    "not rebuilding a second object");

                conflict = conflicting;
                return ReplacementServeStatus.TypeConflict;
            }

            var replacement = factory();
            if (replacement is T typed)
            {
                _ownership.Track(typed as IDisposable);
                _cache.Set(assetName, typed);

                if (_loggedServes.Add(key))
                    info($"[ContentPatcher] Served '{key}' from '{filePath}'");

                value = typed;
                return ReplacementServeStatus.ServedNew;
            }

            if (_loggedFailures.Add(key))
            {
                warning(
                    $"[ContentPatcher] Replacement not usable for '{key}' " +
                    $"(expected {typeof(T).Name}); falling back to original");
            }

            return ReplacementServeStatus.NotUsable;
        }

        /// <summary>
        /// Clears this manager's cache and disposes its replacements. Both steps are attempted even
        /// if one fails. The caller is responsible for calling base.Unload() afterwards (normally in
        /// a finally block).
        /// </summary>
        public void Unload(Action<string> info, Action<Exception> error)
        {
            info($"[ContentPatcher] Unload: cache={_cache.Count} owned={_ownership.Count}");

            try
            {
                try
                {
                    _cache.Clear();
                }
                catch (Exception ex)
                {
                    error(new InvalidOperationException(
                        "[ContentPatcher] Failed to clear replacement cache", ex));
                    throw;
                }
            }
            finally
            {
                try
                {
                    try
                    {
                        _ownership.DisposeAll(ex =>
                            error(new InvalidOperationException(
                                "[ContentPatcher] Failed to dispose replacement asset", ex)));
                    }
                    catch (Exception ex)
                    {
                        error(ex);
                        throw;
                    }
                }
                finally
                {
                    _loggedRequests.Clear();
                    _loggedServes.Clear();
                    _loggedCacheHits.Clear();
                    _loggedFailures.Clear();
                }
            }
        }
    }
}
