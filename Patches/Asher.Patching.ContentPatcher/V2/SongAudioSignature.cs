using System;
using System.IO;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// Cheap content guard for Song files, adapted from the validated Song PoC. Song's internal
    /// constructor accepts random bytes and only fails later in MediaPlayer, so WMA/ASF and MP3
    /// headers are checked here. This is a header check, not a full decode.
    /// </summary>
    public static class SongAudioSignature
    {
        private static readonly byte[] AsfHeader =
        {
            0x30, 0x26, 0xB2, 0x75, 0x8E, 0x66, 0xCF, 0x11,
            0xA6, 0xD9, 0x00, 0xAA, 0x00, 0x62, 0xCE, 0x6C
        };

        public static bool IsSupported(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return false;

            var extension = Path.GetExtension(path);
            if (string.Equals(extension, ".wma", StringComparison.OrdinalIgnoreCase))
                return HasAsfHeader(path);

            if (string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase))
                return HasMp3Header(path);

            return false;
        }

        private static bool HasAsfHeader(string path)
        {
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    var header = new byte[AsfHeader.Length];
                    if (stream.Read(header, 0, header.Length) != header.Length)
                        return false;

                    for (var i = 0; i < AsfHeader.Length; i++)
                    {
                        if (header[i] != AsfHeader[i])
                            return false;
                    }

                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool HasMp3Header(string path)
        {
            try
            {
                using (var stream = File.OpenRead(path))
                {
                    var header = new byte[3];
                    var read = stream.Read(header, 0, header.Length);
                    if (read < 2)
                        return false;

                    if (read >= 3 && header[0] == (byte)'I' && header[1] == (byte)'D' && header[2] == (byte)'3')
                        return true;

                    return header[0] == 0xFF && (header[1] & 0xE0) == 0xE0;
                }
            }
            catch
            {
                return false;
            }
        }
    }
}
