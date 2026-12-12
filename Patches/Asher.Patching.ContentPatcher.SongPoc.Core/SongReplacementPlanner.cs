using System;
using System.IO;

namespace Asher.ContentPatcher.SongPoc
{
    public sealed class SongReplacementPlan
    {
        internal SongReplacementPlan(
            string target,
            SongReplacementType type,
            string fullPath,
            bool enabled)
        {
            Target = target;
            Type = type;
            FullPath = fullPath;
            Enabled = enabled;
        }

        public string Target { get; }
        public SongReplacementType Type { get; }
        public string FullPath { get; }
        public bool Enabled { get; }
    }

    public static class SongReplacementPlanner
    {
        /// <summary>
        /// Validates a manifest entry. A missing Type means Texture2D for v1 back-compat; the Song
        /// session only serves Song plans.
        /// </summary>
        public static bool TryCreate(
            string patchesRoot,
            SongReplacementEntry entry,
            out SongReplacementPlan? plan,
            out string? error)
        {
            plan = null;
            error = null;

            if (string.IsNullOrWhiteSpace(patchesRoot) || !Path.IsPathRooted(patchesRoot))
            {
                error = "patches root must be an absolute path";
                return false;
            }

            if (entry == null)
            {
                error = "replacement entry is required";
                return false;
            }

            var target = NormalizeTarget(entry.Target);
            if (string.IsNullOrWhiteSpace(target))
            {
                error = "target is required";
                return false;
            }

            if (!SongReplacementTypeParser.TryParse(entry.Type, out var type))
            {
                error = "unknown replacement type '" + entry.Type + "'";
                return false;
            }

            if (!TryResolvePath(patchesRoot, entry.FromFile, out var fullPath, out error))
                return false;

            if (type == SongReplacementType.Song)
            {
                if (!SongTargetCatalog.IsSupported(target))
                {
                    error = "unsupported Song target '" + target + "'";
                    return false;
                }

                if (!IsAudioExtension(fullPath))
                {
                    error = "Song requires a .wma or .mp3 file";
                    return false;
                }

                if (!File.Exists(fullPath))
                {
                    error = "file not found: " + fullPath;
                    return false;
                }

                plan = new SongReplacementPlan(target, type, fullPath, entry.Enabled);
                return true;
            }

            // Texture2D is accepted only to prove v1 back-compat; the Song PoC never serves it.
            if (!IsImageExtension(fullPath))
            {
                error = "Texture2D requires an image file";
                return false;
            }

            if (!File.Exists(fullPath))
            {
                error = "file not found: " + fullPath;
                return false;
            }

            plan = new SongReplacementPlan(target, type, fullPath, entry.Enabled);
            return true;
        }

        public static string NormalizeTarget(string? target)
        {
            if (string.IsNullOrWhiteSpace(target))
                return string.Empty;

            var value = target!.Trim().Replace('\\', '/');
            while (value.StartsWith("Content/", StringComparison.OrdinalIgnoreCase))
                value = value.Substring("Content/".Length);

            if (value.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(0, value.Length - 4);

            return value.Trim('/');
        }

        private static bool IsAudioExtension(string path)
        {
            var extension = Path.GetExtension(path);
            return string.Equals(extension, ".wma", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".mp3", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsImageExtension(string path)
        {
            var extension = Path.GetExtension(path);
            return string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase)
                   || string.Equals(extension, ".bmp", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryResolvePath(
            string root,
            string relative,
            out string fullPath,
            out string? error)
        {
            fullPath = string.Empty;
            error = null;

            if (string.IsNullOrWhiteSpace(relative))
            {
                error = "fromFile is required";
                return false;
            }

            if (Path.IsPathRooted(relative))
            {
                error = "fromFile must be relative to the patches folder";
                return false;
            }

            var normalizedRoot = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            var candidate = Path.GetFullPath(Path.Combine(normalizedRoot, relative));

            if (!candidate.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                error = "fromFile escapes the patches folder";
                return false;
            }

            fullPath = candidate;
            return true;
        }
    }
}
