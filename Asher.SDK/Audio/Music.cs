using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Asher.SDK.Audio
{
    /// <summary>Compatibility alias for mods compiled against the previous SDK name.</summary>
    public static class Music
    {
        [Obsolete("Use Asher.SDK.Audio.MusicReplacer.Replace instead.")]
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Replace(string cue, string assetPath)
        {
            MusicReplacer.Register(cue, assetPath, Assembly.GetCallingAssembly());
        }

        public static IReadOnlyList<MusicReplacement> GetReplacements()
        {
            return MusicReplacer.GetReplacements();
        }

        public static void Clear()
        {
            MusicReplacer.Clear();
        }
    }
}
