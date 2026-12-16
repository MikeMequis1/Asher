using System;
using System.IO;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>Chooses the strict PCM16 WAV reader or the Media Foundation reader by file type.</summary>
    public static class PcmSourceFactory
    {
        public static readonly string[] SupportedExtensions = { ".wav", ".mp3", ".m4a", ".aac" };

        public static bool IsSupportedExtension(string path)
        {
            string extension = Path.GetExtension(path);
            for (int i = 0; i < SupportedExtensions.Length; i++)
            {
                if (string.Equals(extension, SupportedExtensions[i], StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }

        public static bool IsSupportedAsset(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || !IsSupportedExtension(path))
                return false;
            try
            {
                using (var source = Open(path, false))
                    return source.TotalFrames > 0;
            }
            catch
            {
                return false;
            }
        }

        public static IPcmSource Open(string path, bool loop)
        {
            if (!File.Exists(path))
                throw new MusicAssetException("asset not found: " + path);

            string extension = Path.GetExtension(path);
            if (string.Equals(extension, ".wav", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    return WavPcmReader.Open(path, loop);
                }
                catch (MusicAssetException)
                {
                    // Non-PCM16 WAV variants (float, 24-bit, ADPCM, law/GSM) go through Media Foundation.
                    return MfPcmReader.Open(path, loop);
                }
            }
            if (string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".m4a", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(extension, ".aac", StringComparison.OrdinalIgnoreCase))
            {
                return MfPcmReader.Open(path, loop);
            }

            throw new MusicAssetException("unsupported audio format: " +
                (string.IsNullOrEmpty(extension) ? "(none)" : extension));
        }
    }
}
