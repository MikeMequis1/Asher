using System;
using System.Collections.Generic;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>
    /// Per-cue attenuation from the original Dust sound bank (`music_sounds.xsb`, `volumeRaw`).
    /// XACT applies sound + track volume as dB before the category volume; this table keeps the
    /// replacement sitting in the same place in the mix. Values were extracted from the shipped
    /// bank in Stage 25; track volume is 180 (unity) for every music cue.
    /// </summary>
    public static class CueVolumeMap
    {
        private static readonly Dictionary<string, int> Raw = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            { "forest", 73 },
            { "glade", 76 },
            { "boss1", 67 },
            { "beauty", 78 },
            { "snow", 73 },
            { "cave", 69 },
            { "villageforest", 90 },
            { "challenge", 69 },
            { "villagecave", 90 },
            { "boss2", 67 },
            { "boss3", 67 },
            { "lava", 73 },
            { "grave", 75 },
            { "mansionchase", 73 },
            { "villagelava", 90 },
            { "souls", 80 },
            { "gaius", 80 },
            { "deathcrawl", 80 },
            { "hyperdub", 120 },
            { "worldmap", 85 }
        };

        public static float GainFor(string cue)
        {
            int value;
            if (cue != null && Raw.TryGetValue(cue, out value))
                return (float)VolumeRawToAmplitude(value);
            return 1f;
        }

        /// <summary>FAudio read_volbyte + CalculateAmplitudeRatio (FACT_internal.c).</summary>
        public static double VolumeRawToAmplitude(int raw)
        {
            if (raw <= 0) return 0.0;
            if (raw > 255) raw = 255;
            double decibels = 3969.0 * Math.Log10(raw / 28240.0) + 8715.0;
            return Math.Pow(10.0, decibels / 2000.0);
        }
    }
}
