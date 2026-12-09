using System;
using System.Threading;

namespace Asher.SDK.Session
{
    /// <summary>
    /// Process-wide access point for the normalized session snapshot.
    /// Consumers (e.g. a future Rich Presence module) use this instead of game types.
    /// </summary>
    public static class SessionStateHub
    {
        private static ISessionStateSource? _source;
        private static SessionSnapshot _last = SessionSnapshot.Unavailable;

        public static void Register(ISessionStateSource source)
        {
            if (source == null)
                throw new ArgumentNullException(nameof(source));

            Volatile.Write(ref _source, source);
        }

        public static void Unregister(ISessionStateSource source)
        {
            if (source == null)
                return;

            if (ReferenceEquals(Volatile.Read(ref _source), source))
            {
                Volatile.Write(ref _source, null);
                Volatile.Write(ref _last, SessionSnapshot.Unavailable);
            }
        }

        /// <summary>
        /// Returns the latest snapshot. False means no provider or no usable snapshot.
        /// </summary>
        public static bool TryGetSnapshot(out SessionSnapshot snapshot)
        {
            var source = Volatile.Read(ref _source);
            if (source != null && source.TryGetSnapshot(out snapshot))
            {
                Volatile.Write(ref _last, snapshot);
                return true;
            }

            snapshot = Volatile.Read(ref _last);
            return false;
        }

        public static SessionSnapshot Current =>
            Volatile.Read(ref _source) is { } source && source.TryGetSnapshot(out var snapshot)
                ? snapshot
                : Volatile.Read(ref _last);
    }
}
