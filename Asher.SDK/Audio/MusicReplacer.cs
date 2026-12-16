using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Asher.SDK.Audio
{
    /// <summary>One cue-to-asset replacement registered by a mod or the music replacer configuration.</summary>
    public sealed class MusicReplacement
    {
        public string Cue { get; set; }
        public string AssetPath { get; set; }
        public bool Enabled { get; set; }
    }

    /// <summary>
    /// Minimal public API for music replacement. Registration only stores a validated absolute
    /// asset path; playback, threads and FAudio stay inside the music replacer patch module.
    /// </summary>
    public static class MusicReplacer
    {
        private static readonly object Sync = new object();
        private static readonly List<MusicReplacement> Replacements = new List<MusicReplacement>();

        /// <summary>
        /// Replaces a Dust music cue with an audio asset shipped next to the calling mod.
        /// The path is relative to the calling assembly's directory; traversal outside that
        /// directory is rejected.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Replace(string cue, string assetPath)
        {
            Register(cue, assetPath, Assembly.GetCallingAssembly());
        }

        internal static void Register(string cue, string assetPath, Assembly caller)
        {
            if (string.IsNullOrWhiteSpace(cue))
                throw new ArgumentException("cue is required", "cue");
            if (string.IsNullOrWhiteSpace(assetPath))
                throw new ArgumentException("assetPath is required", "assetPath");
            if (Path.IsPathRooted(assetPath))
                throw new ArgumentException("assetPath must be relative to the mod directory", "assetPath");

            string modDirectory;
            try
            {
                modDirectory = Path.GetDirectoryName(caller.Location);
            }
            catch
            {
                modDirectory = null;
            }
            if (string.IsNullOrEmpty(modDirectory))
                throw new InvalidOperationException("cannot resolve the calling mod directory");

            string fullPath = Path.GetFullPath(Path.Combine(modDirectory, assetPath));
            string root = modDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (!fullPath.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("assetPath escapes the mod directory", "assetPath");
            if (ContainsReparsePoint(modDirectory, fullPath))
                throw new ArgumentException("assetPath contains a symbolic link or junction", "assetPath");
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("music asset not found", fullPath);

            lock (Sync)
            {
                var existing = Replacements.Find(r => string.Equals(r.Cue, cue, StringComparison.Ordinal));
                if (existing == null)
                {
                    Replacements.Add(new MusicReplacement
                    {
                        Cue = cue,
                        AssetPath = fullPath,
                        Enabled = true
                    });
                }
                else
                {
                    existing.AssetPath = fullPath;
                    existing.Enabled = true;
                }
            }
        }

        private static bool ContainsReparsePoint(string root, string candidate)
        {
            var normalizedRoot = Path.GetFullPath(root)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var normalizedCandidate = Path.GetFullPath(candidate);
            if (normalizedCandidate.Length <= normalizedRoot.Length)
                return false;

            var relative = normalizedCandidate.Substring(normalizedRoot.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var current = normalizedRoot;
            foreach (var segment in relative.Split(
                         new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
                         StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, segment);
                if (!File.Exists(current) && !Directory.Exists(current))
                    break;
                try
                {
                    if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                        return true;
                }
                catch
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Returns a snapshot of the registered replacements.</summary>
        public static IReadOnlyList<MusicReplacement> GetReplacements()
        {
            lock (Sync)
            {
                var copy = new List<MusicReplacement>(Replacements.Count);
                foreach (var item in Replacements)
                {
                    copy.Add(new MusicReplacement
                    {
                        Cue = item.Cue,
                        AssetPath = item.AssetPath,
                        Enabled = item.Enabled
                    });
                }
                return copy;
            }
        }

        /// <summary>Removes all registrations. Intended for tests and controlled reloads.</summary>
        public static void Clear()
        {
            lock (Sync) Replacements.Clear();
        }
    }
}
