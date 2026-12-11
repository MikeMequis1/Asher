using System;

namespace Asher.ContentPatcher.SongPoc
{
    /// <summary>
    /// Exact asset-name gate for the adapter. Only the configured Song target may be served; every
    /// other asset, including similar names, must fall through to the original ContentManager.
    /// </summary>
    public static class SongTargetMatcher
    {
        public static bool IsMatch(SongReplacementPlan? plan, string? assetName)
        {
            if (plan == null || !plan.Enabled)
                return false;

            var normalized = SongReplacementPlanner.NormalizeTarget(assetName);
            return normalized.Length > 0
                   && string.Equals(normalized, plan.Target, StringComparison.OrdinalIgnoreCase);
        }
    }
}
