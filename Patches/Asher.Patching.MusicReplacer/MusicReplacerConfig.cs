using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace Asher.Patching.MusicReplacer
{
    public sealed class MusicReplacerConfigEntry
    {
        public string Cue { get; set; }
        public string Asset { get; set; }
        public bool Enabled { get; set; } = true;
        public double? GainDb { get; set; }
    }

    public sealed class MusicReplacerConfigDocument
    {
        public int Version { get; set; }
        public List<MusicReplacerConfigEntry> Replacements { get; set; }
    }

    /// <summary>
    /// Declarative replacements shipped in the module folder. Assets are relative to that folder;
    /// paths escaping it are rejected. A malformed entry is logged and skipped, leaving the
    /// original cue active.
    /// </summary>
    public sealed class MusicReplacerConfig
    {
        public const string FileName = "music-replacer.json";
        public const string LegacyFolderName = "Asher.Patching.Audio";
        public const string LegacyFileName = "audio.json";
        public string ModuleDirectory { get; private set; }
        public string NativePath { get; private set; }
        public string ConfigPath { get; private set; }
        public IReadOnlyList<ResolvedCue> Cues { get { return _cues; } }

        private readonly List<ResolvedCue> _cues = new List<ResolvedCue>();

        private MusicReplacerConfig(string supportDirectory, string configDirectory, string configPath)
        {
            ModuleDirectory = configDirectory;
            ConfigPath = configPath;
            NativePath = Path.Combine(supportDirectory, "FAudio.dll");
        }

        public static MusicReplacerConfig Load(string moduleDirectory)
        {
            string configDirectory = moduleDirectory;
            string configPath = Path.Combine(moduleDirectory, FileName);
            if (!File.Exists(configPath))
            {
                string parent = Path.GetDirectoryName(Path.GetFullPath(moduleDirectory)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                string legacyDirectory = string.IsNullOrEmpty(parent)
                    ? null
                    : Path.Combine(parent, LegacyFolderName);
                string legacyConfig = string.IsNullOrEmpty(legacyDirectory)
                    ? null
                    : Path.Combine(legacyDirectory, LegacyFileName);
                if (!string.IsNullOrEmpty(legacyConfig) && File.Exists(legacyConfig))
                {
                    configDirectory = legacyDirectory;
                    configPath = legacyConfig;
                    MusicReplacerLog.Write("config", null, "legacy_config", configPath);
                }
            }

            var config = new MusicReplacerConfig(moduleDirectory, configDirectory, configPath);
            if (!File.Exists(config.ConfigPath))
            {
                MusicReplacerLog.Write("config", null, "missing", config.ConfigPath);
                return config;
            }

            try
            {
                var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                var document = serializer.Deserialize<MusicReplacerConfigDocument>(File.ReadAllText(config.ConfigPath));
                if (document == null || document.Replacements == null)
                {
                    MusicReplacerLog.Write("config", null, "invalid", "no replacements array");
                    return config;
                }
                if (document.Version != 1)
                {
                    MusicReplacerLog.Write("config", null, "invalid", "unsupported version " + document.Version);
                    return config;
                }

                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var entry in document.Replacements)
                {
                    if (entry == null || string.IsNullOrWhiteSpace(entry.Cue) || !entry.Enabled)
                        continue;
                    if (string.IsNullOrWhiteSpace(entry.Asset))
                    {
                        MusicReplacerLog.Write("config", entry.Cue, "invalid", "asset is empty");
                        continue;
                    }
                    if (!seen.Add(entry.Cue))
                    {
                        MusicReplacerLog.Write("config", entry.Cue, "invalid", "duplicate cue");
                        continue;
                    }

                    string fullPath;
                    if (!TryResolve(configDirectory, entry.Asset, out fullPath))
                    {
                        MusicReplacerLog.Write("config", entry.Cue, "invalid", "path escapes module directory: " + entry.Asset);
                        continue;
                    }
                    if (!File.Exists(fullPath))
                    {
                        MusicReplacerLog.Write("config", entry.Cue, "invalid", "asset not found: " + entry.Asset);
                        continue;
                    }
                    if (!IsSupportedAsset(fullPath))
                    {
                        MusicReplacerLog.Write("config", entry.Cue, "invalid", "unsupported audio asset: " + entry.Asset);
                        continue;
                    }

                    double gainDb = entry.GainDb ?? 0;
                    if (!GainMath.IsValid(gainDb))
                    {
                        MusicReplacerLog.Write("config", entry.Cue, "invalid",
                            "gainDb out of range: " + gainDb.ToString(System.Globalization.CultureInfo.InvariantCulture));
                        continue;
                    }

                    config._cues.Add(new ResolvedCue(entry.Cue, fullPath, gainDb));
                    MusicReplacerLog.Write("config", entry.Cue, "resolved",
                        fullPath + " gainDb=" + gainDb.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            catch (Exception ex)
            {
                MusicReplacerLog.Write("config", null, "invalid", ex.GetType().Name + ": " + ex.Message);
            }
            return config;
        }

        public static bool TryResolve(string moduleDirectory, string asset, out string fullPath)
        {
            fullPath = null;
            if (string.IsNullOrWhiteSpace(asset) || Path.IsPathRooted(asset))
                return false;
            string root = Path.GetFullPath(moduleDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            string candidate = Path.GetFullPath(Path.Combine(moduleDirectory, asset));
            if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return false;
            if (ContainsReparsePoint(moduleDirectory, candidate))
                return false;
            fullPath = candidate;
            return true;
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

        public static bool IsSupportedAsset(string path)
        {
            return PcmSourceFactory.IsSupportedAsset(path);
        }
    }

    public sealed class ResolvedCue
    {
        public string Cue { get; private set; }
        public string AssetPath { get; private set; }
        public double GainDb { get; private set; }
        public ResolvedCue(string cue, string assetPath) : this(cue, assetPath, 0) { }
        public ResolvedCue(string cue, string assetPath, double gainDb)
        {
            Cue = cue;
            AssetPath = assetPath;
            GainDb = gainDb;
        }
    }
}
