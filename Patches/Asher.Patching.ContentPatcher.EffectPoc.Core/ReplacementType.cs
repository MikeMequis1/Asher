using System;

namespace Asher.ContentPatcher.EffectPoc
{
    public enum ReplacementType
    {
        Texture2D,
        Effect
    }

    public static class ReplacementTypeParser
    {
        public static bool TryParse(string? value, out ReplacementType type)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                type = ReplacementType.Texture2D;
                return true;
            }

            if (string.Equals(value, "Texture2D", StringComparison.OrdinalIgnoreCase))
            {
                type = ReplacementType.Texture2D;
                return true;
            }

            if (string.Equals(value, "Effect", StringComparison.OrdinalIgnoreCase))
            {
                type = ReplacementType.Effect;
                return true;
            }

            type = default;
            return false;
        }

        public static string ToManifestName(ReplacementType type) =>
            type == ReplacementType.Effect ? "Effect" : "Texture2D";
    }
}
