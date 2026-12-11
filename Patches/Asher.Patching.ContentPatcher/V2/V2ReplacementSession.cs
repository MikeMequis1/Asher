using System;
using System.Collections.Generic;
using System.IO;

namespace Asher.Patching.ContentPatcher.V2
{
    public enum V2ServeStatus
    {
        NotUsable,
        ServedNew,
        ServedCached,
        TypeConflict
    }

    /// <summary>
    /// Framework-agnostic serving/cache/ownership state for one v2 manager. A loader creates the
    /// asset; this session caches it per asset name, owns it once, and consults the loader's
    /// disposal policy so a Song still in use by MediaPlayer is not disposed. Operational logging is
    /// deduplicated per session and reset on Unload.
    /// </summary>
    internal sealed class V2ReplacementSession
    {
        private readonly string _managerId;

        /// <summary>
        /// <paramref name="managerId"/> is the identity of the ContentManager that owns this session.
        /// When present it is appended to every lifecycle line so request/serve/unload can be
        /// correlated. Tests may omit it; production always passes one.
        /// </summary>
        public V2ReplacementSession(string managerId = null)
        {
            _managerId = managerId;
        }

        private string Suffix => string.IsNullOrEmpty(_managerId) ? string.Empty : " managerId=" + _managerId;

        private readonly Dictionary<string, object> _cache =
            new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        private readonly List<OwnedReplacement> _owned = new List<OwnedReplacement>();
        private readonly List<OwnedReplacement> _deferred = new List<OwnedReplacement>();

        private readonly HashSet<string> _loggedRequests = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _loggedServes = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _loggedCacheHits = new HashSet<string>(StringComparer.Ordinal);
        private readonly HashSet<string> _loggedFailures = new HashSet<string>(StringComparer.Ordinal);

        public int CacheCount => _cache.Count;

        public int OwnedCount => _owned.Count;

        public int DeferredCount => _deferred.Count;

        public V2ServeStatus TryServe<T>(
            string assetName,
            AssetReplacementEntry entry,
            IAssetLoaderRegistry registry,
            object contentManager,
            Action<string> info,
            Action<string> warning,
            Action<string> error,
            out T value,
            out object conflict)
        {
            value = default(T);
            conflict = null;

            var key = assetName + "|" + typeof(T).FullName;
            if (_loggedRequests.Add(key))
                info("[ContentPatcherV2] Requested '" + key + "'" + Suffix);

            object existing;
            if (!string.IsNullOrEmpty(assetName) && _cache.TryGetValue(assetName, out existing))
            {
                if (existing is T cached)
                {
                    if (_loggedCacheHits.Add(key))
                        info("[ContentPatcherV2] Served '" + key + "' (cached, cache=" +
                             _cache.Count + " owned=" + _owned.Count + " deferred=" + _deferred.Count + ")" + Suffix);

                    value = cached;
                    return V2ServeStatus.ServedCached;
                }

                error(
                    "[ContentPatcherV2] Cached replacement for '" + assetName + "' is '" +
                    existing.GetType().FullName + "' but '" + typeof(T).FullName +
                    "' was requested; not rebuilding a second object");

                conflict = existing;
                return V2ServeStatus.TypeConflict;
            }

            if (entry == null || registry == null)
            {
                if (_loggedFailures.Add(key))
                    warning("[ContentPatcherV2] No replacement entry for '" + key + "'; falling back to original");
                return V2ServeStatus.NotUsable;
            }

            var loader = registry.ResolveByTypeName(entry.TypeName);
            if (loader == null)
            {
                if (_loggedFailures.Add(key))
                {
                    warning(
                        "[ContentPatcherV2] No loader registered for type '" + entry.TypeName +
                        "' (target '" + entry.Target + "'); falling back to original");
                }
                return V2ServeStatus.NotUsable;
            }

            if (!loader.CanLoad(typeof(T)))
            {
                if (_loggedFailures.Add(key))
                {
                    warning(
                        "[ContentPatcherV2] Manifest type '" + entry.TypeName + "' cannot load '" +
                        typeof(T).FullName + "' for '" + assetName + "'; falling back to original");
                }
                return V2ServeStatus.NotUsable;
            }

            object loaded;
            string loadError;
            var context = new AssetLoadContext(
                contentManager,
                typeof(T),
                entry.ResolvedFile,
                entry.Metadata,
                info,
                entry.Target);

            if (!loader.TryLoad(context, out loaded, out loadError) || !(loaded is T typed))
            {
                if (_loggedFailures.Add(key))
                {
                    warning(
                        "[ContentPatcherV2] Replacement not usable for '" + key +
                        "' target='" + entry.Target + "' file='" + Path.GetFileName(entry.ResolvedFile) + "'" +
                        (string.IsNullOrEmpty(loadError) ? string.Empty : (": " + loadError)) +
                        "; falling back to original");
                }
                return V2ServeStatus.NotUsable;
            }

            if (loader.OwnsInstance)
            {
                var disposable = typed as IDisposable;
                if (disposable != null)
                    Track(disposable, loader.DisposalPolicy);
            }

            _cache[assetName] = typed;

            if (_loggedServes.Add(key))
                info("[ContentPatcherV2] Served '" + key + "' from '" + Path.GetFileName(entry.ResolvedFile) +
                     "' (new, cache=" + _cache.Count + " owned=" + _owned.Count +
                     " deferred=" + _deferred.Count + ")" + Suffix);

            value = typed;
            return V2ServeStatus.ServedNew;
        }

        /// <summary>
        /// Clears the cache and disposes owned replacements. Replacements whose policy refuses
        /// disposal (Song still active in MediaPlayer) are retained and retried on the next Unload.
        /// Failures are logged and never stop the remaining disposals.
        /// </summary>
        public void Unload(Action<string> info, Action<Exception> error)
        {
            info(
                "[ContentPatcherV2] Unload start: cache=" + _cache.Count +
                " owned=" + _owned.Count + " deferred=" + _deferred.Count + Suffix);

            var pending = new List<OwnedReplacement>(_owned.Count + _deferred.Count);
            pending.AddRange(_owned);
            pending.AddRange(_deferred);
            _owned.Clear();
            _deferred.Clear();
            _cache.Clear();

            var disposed = 0;
            var failed = 0;

            foreach (var item in pending)
            {
                var typeName = item.Instance.GetType().Name;
                var canDispose = true;
                if (item.Policy != null)
                {
                    try
                    {
                        canDispose = item.Policy.CanDispose(item.Instance);
                    }
                    catch (Exception ex)
                    {
                        canDispose = false;
                        error(new InvalidOperationException(
                            "[ContentPatcherV2] Disposal policy failed for '" + typeName +
                            "'; keeping the replacement alive", ex));
                    }
                }

                if (!canDispose)
                {
                    _deferred.Add(item);
                    info("[ContentPatcherV2] Deferred dispose: '" + typeName +
                         "' is still in use (deferred=" + _deferred.Count + ")" + Suffix);
                    continue;
                }

                try
                {
                    item.Instance.Dispose();
                    disposed++;
                    info("[ContentPatcherV2] Disposed replacement '" + typeName + "'" + Suffix);
                }
                catch (Exception ex)
                {
                    failed++;
                    error(new InvalidOperationException(
                        "[ContentPatcherV2] Failed to dispose replacement '" + typeName + "'", ex));
                }
            }

            info(
                "[ContentPatcherV2] Unload complete: disposed=" + disposed +
                " failed=" + failed + " deferred=" + _deferred.Count +
                " cache=" + _cache.Count + Suffix);

            _loggedRequests.Clear();
            _loggedServes.Clear();
            _loggedCacheHits.Clear();
            _loggedFailures.Clear();
        }

        private void Track(IDisposable instance, IReplacementDisposalPolicy policy)
        {
            foreach (var owned in _owned)
            {
                if (ReferenceEquals(owned.Instance, instance))
                    return;
            }

            foreach (var owned in _deferred)
            {
                if (ReferenceEquals(owned.Instance, instance))
                    return;
            }

            _owned.Add(new OwnedReplacement(instance, policy));
        }

        private sealed class OwnedReplacement
        {
            public OwnedReplacement(IDisposable instance, IReplacementDisposalPolicy policy)
            {
                Instance = instance;
                Policy = policy;
            }

            public IDisposable Instance { get; }
            public IReplacementDisposalPolicy Policy { get; }
        }
    }
}
