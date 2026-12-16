using System.Threading;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// Process-wide sequence used to give every wrapped ContentManager a stable, unambiguous identity
    /// for the lifetime of the process. Identity is deliberately not derived from the root directory:
    /// several managers share the same root ("Content") and must still be distinguishable in logs.
    /// Nothing strong is retained here — the id is a string stored on the manager instance.
    /// </summary>
    internal static class ContentManagerIdentity
    {
        private static int _next;

        public static string Next()
        {
            var value = Interlocked.Increment(ref _next);
            return "CM-" + value.ToString("D4");
        }
    }
}
