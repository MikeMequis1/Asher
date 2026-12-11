using System;

namespace Asher.ContentPatcher.SongPoc
{
    /// <summary>
    /// Stable Song targets confirmed in the Dust assembly. The PoC starts with the controlled
    /// credits track; cutscene narration and dialogue voices can be added after runtime validation.
    /// </summary>
    public static class SongTargetCatalog
    {
        // The endcredits target was explicitly excluded from this PoC. Narration is a real Song
        // loaded by Cutscene.LoadContent; the Abadis Forest soundtrack is XACT and is not a Song.
        public const string Narration000 = "voice/Narration/narration_000";

        public static bool IsSupported(string? target) =>
            string.Equals(
                SongReplacementPlanner.NormalizeTarget(target),
                Narration000,
                StringComparison.OrdinalIgnoreCase);
    }
}
