using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// Tracks disposable objects created by a <see cref="PatchedContentManager"/> and disposes
    /// them exactly once, by object identity. Framework-agnostic so it can be unit tested without
    /// XNA (the test project links this source file).
    /// </summary>
    internal sealed class ReplacementOwnership
    {
        private readonly object _sync = new object();
        private readonly HashSet<IDisposable> _items = new HashSet<IDisposable>(ReferenceComparer.Instance);

        public int Count
        {
            get
            {
                lock (_sync)
                    return _items.Count;
            }
        }

        public void Track(IDisposable item)
        {
            if (item == null)
                return;

            lock (_sync)
                _items.Add(item);
        }

        /// <summary>
        /// Takes a snapshot, clears the registry, then disposes every item once. Failures are
        /// reported through <paramref name="onError"/> and never stop the remaining disposals.
        /// An exception thrown by the callback is swallowed so it cannot interrupt cleanup.
        /// </summary>
        public void DisposeAll(Action<Exception>? onError)
        {
            IDisposable[] snapshot;
            lock (_sync)
            {
                if (_items.Count == 0)
                    return;

                snapshot = new IDisposable[_items.Count];
                _items.CopyTo(snapshot);
                _items.Clear();
            }

            foreach (var item in snapshot)
            {
                try
                {
                    item.Dispose();
                }
                catch (Exception ex)
                {
                    try
                    {
                        onError?.Invoke(ex);
                    }
                    catch
                    {
                        // Cleanup logging must not prevent the remaining disposals.
                    }
                }
            }
        }

        private sealed class ReferenceComparer : IEqualityComparer<IDisposable>
        {
            public static readonly ReferenceComparer Instance = new ReferenceComparer();

            public bool Equals(IDisposable? x, IDisposable? y) => ReferenceEquals(x, y);

            public int GetHashCode(IDisposable obj) => RuntimeHelpers.GetHashCode(obj);
        }
    }
}
