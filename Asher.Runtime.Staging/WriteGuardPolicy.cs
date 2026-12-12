using System;
using System.Collections.Generic;

namespace Asher.Runtime.Staging
{
    public enum GuardDecision
    {
        Allowed,
        Blocked
    }

    /// <summary>
    /// Path classification for the audit-mode write guard.
    /// Everything outside the explicit allowlist is blocked (fail-closed). Reads are never hooked.
    /// </summary>
    public sealed class WriteGuardPolicy
    {
        private readonly List<string> _allowRoots = new List<string>();

        public WriteGuardPolicy(IEnumerable<string> allowRoots)
        {
            if (allowRoots == null) throw new ArgumentNullException("allowRoots");
            foreach (var root in allowRoots)
            {
                if (string.IsNullOrWhiteSpace(root)) continue;
                try
                {
                    _allowRoots.Add(StagingPaths.Normalize(root));
                }
                catch (StagingPathException)
                {
                    // An invalid allow root is simply not allowed.
                }
            }
        }

        public IReadOnlyList<string> AllowRoots
        {
            get { return _allowRoots; }
        }

        public GuardDecision Classify(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return GuardDecision.Blocked;

            string canonical;
            try
            {
                canonical = StagingPaths.Normalize(path);
            }
            catch (StagingPathException)
            {
                return GuardDecision.Blocked;
            }

            foreach (var root in _allowRoots)
            {
                if (StagingPaths.IsUnder(root, canonical))
                {
                    return GuardDecision.Allowed;
                }
            }

            return GuardDecision.Blocked;
        }
    }
}
