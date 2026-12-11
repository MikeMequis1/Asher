using System;

namespace Asher.ContentPatcher.SongPoc
{
    public enum SongReplacementType
    {
        Texture2D,
        Song
    }

    public static class SongReplacementTypeParser
    {
        public static bool TryParse(string? value, out SongReplacementType type)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                type = SongReplacementType.Texture2D;
                return true;
            }

            if (string.Equals(value, "Texture2D", StringComparison.OrdinalIgnoreCase))
            {
                type = SongReplacementType.Texture2D;
                return true;
            }

            if (string.Equals(value, "Song", StringComparison.OrdinalIgnoreCase))
            {
                type = SongReplacementType.Song;
                return true;
            }

            type = default;
            return false;
        }

        public static string ToManifestName(SongReplacementType type) =>
            type == SongReplacementType.Song ? "Song" : "Texture2D";
    }
}
