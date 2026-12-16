using System;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>
    /// Per-cue user gain. The value is stored in decibels and converted to a linear multiplier
    /// that multiplies the shipped XACT attenuation; 0 dB is unity so existing configs are unchanged.
    /// </summary>
    public static class GainMath
    {
        public const double MinDb = -24;
        public const double MaxDb = 12;

        public static bool IsValid(double gainDb)
        {
            return !double.IsNaN(gainDb) && !double.IsInfinity(gainDb)
                && gainDb >= MinDb && gainDb <= MaxDb;
        }

        public static double FromDb(double gainDb)
        {
            if (gainDb == 0) return 1.0;
            return Math.Pow(10.0, gainDb / 20.0);
        }
    }
}
