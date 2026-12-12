using Asher.SDK.Audio;
using System;
using System.Collections.Generic;

namespace Asher.Patching.Audio
{
    /// <summary>Merges declarative config entries with Asher.SDK.Audio.Music registrations.</summary>
    public sealed class AudioCueResolver
    {
        private readonly AudioConfig _config;
        private readonly Dictionary<string, ResolvedCue> _configured = new Dictionary<string, ResolvedCue>(StringComparer.Ordinal);
        private readonly HashSet<string> _validated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public AudioCueResolver(AudioConfig config)
        {
            _config = config;
            if (config == null) return;
            foreach (var cue in config.Cues)
                _configured[cue.Cue] = cue;
        }

        public IEnumerable<string> Cues { get { return _configured.Keys; } }

        public bool IsConfigured(string cue)
        {
            string path;
            return TryResolve(cue, out path);
        }

        public bool TryResolve(string cue, out string assetPath)
        {
            double gainDb;
            return TryResolve(cue, out assetPath, out gainDb);
        }

        public bool TryResolve(string cue, out string assetPath, out double gainDb)
        {
            assetPath = null;
            gainDb = 0;
            if (string.IsNullOrEmpty(cue)) return false;

            // SDK registrations win: a mod explicitly asked for this cue.
            foreach (var replacement in Music.GetReplacements())
            {
                if (!replacement.Enabled || !string.Equals(replacement.Cue, cue, StringComparison.Ordinal))
                    continue;
                if (IsUsable(replacement.AssetPath))
                {
                    assetPath = replacement.AssetPath;
                    return true;
                }
                AudioLog.Write("resolve", cue, "invalid", "registered asset is missing/invalid: " + replacement.AssetPath);
            }

            ResolvedCue configured;
            if (_configured.TryGetValue(cue, out configured) && IsUsable(configured.AssetPath))
            {
                assetPath = configured.AssetPath;
                gainDb = configured.GainDb;
                return true;
            }
            return false;
        }

        private bool IsUsable(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (_validated.Contains(path)) return true;
            if (!System.IO.File.Exists(path) || !AudioConfig.IsSupportedWave(path)) return false;
            _validated.Add(path);
            return true;
        }
    }
}
