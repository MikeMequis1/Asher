using System;
using System.Collections.Generic;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// Per-ContentManager replacement cache: one entry per asset name, case-insensitive, without the
    /// type in the key. This cache normalizes only directory separators; the registry has its own
    /// normalization (including Content/ and .xnb handling), so equivalent spellings accepted by the
    /// registry are not guaranteed to share a cache entry. Dust asset names observed so far are flat
    /// ("gfx/ui/main_menu"), where both forms coincide.
    /// Framework-agnostic so it can be unit tested without XNA.
    /// </summary>
    internal sealed class ReplacementCache
    {
        private readonly object _sync = new object();
        private readonly Dictionary<string, object> _items =
            new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        public int Count
        {
            get
            {
                lock (_sync)
                    return _items.Count;
            }
        }

        public bool TryGet<T>(string assetName, out T value, out object? conflicting)
        {
            value = default!;
            conflicting = null;

            if (string.IsNullOrEmpty(assetName))
                return false;

            lock (_sync)
            {
                if (!_items.TryGetValue(GetKey(assetName), out var existing))
                    return false;

                if (existing is T typed)
                {
                    value = typed;
                    return true;
                }

                conflicting = existing;
                return false;
            }
        }

        public void Set(string assetName, object value)
        {
            if (string.IsNullOrEmpty(assetName) || value == null)
                return;

            lock (_sync)
                _items[GetKey(assetName)] = value;
        }

        public void Clear()
        {
            lock (_sync)
                _items.Clear();
        }

        // Only separator normalization happens here. This is not TitleContainer.GetCleanPath: it does
        // not collapse '.'/'..' segments and does not strip Content/ or .xnb (registry concerns).
        // Dust asset names observed so far contain none of those forms.
        private static string GetKey(string assetName) => assetName.Replace('\\', '/');
    }
}
