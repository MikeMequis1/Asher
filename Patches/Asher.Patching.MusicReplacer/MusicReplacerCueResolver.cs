using System;
using System.Collections.Generic;
using Asher.SDK.Audio;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>Merges declarative config entries with Asher.SDK.Audio.MusicReplacer registrations.</summary>
    public sealed class MusicReplacerCueResolver
    {
        private readonly MusicReplacerConfig _config;
        private readonly Dictionary<string, ResolvedCue> _configured = new Dictionary<string, ResolvedCue>(StringComparer.Ordinal);
        private readonly HashSet<string> _validated = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _reportedPrecedence = new HashSet<string>(StringComparer.Ordinal);

        public MusicReplacerCueResolver(MusicReplacerConfig config)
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

            ResolvedCue configured;
            bool hasConfigured = _configured.TryGetValue(cue, out configured);
            // The declarative gain is cue-level user configuration; it applies whichever source
            // supplies the asset so an SDK registration cannot silently discard the slider value.
            double configuredGainDb = hasConfigured ? configured.GainDb : 0;

            // SDK registrations win the asset slot: a mod explicitly asked for this cue.
            foreach (var replacement in Asher.SDK.Audio.MusicReplacer.GetReplacements())
            {
                if (!replacement.Enabled || !string.Equals(replacement.Cue, cue, StringComparison.Ordinal))
                    continue;
                if (IsUsable(replacement.AssetPath))
                {
                    assetPath = replacement.AssetPath;
                    gainDb = configuredGainDb;
                    if (hasConfigured && _reportedPrecedence.Add(cue))
                    {
                        MusicReplacerLog.Write("resolve", cue, "precedence",
                            "sdk asset=" + replacement.AssetPath +
                            " config asset=" + configured.AssetPath +
                            " gainDb=" + configuredGainDb.ToString(System.Globalization.CultureInfo.InvariantCulture) +
                            " (sdk wins asset; config wins gain)");
                    }
                    return true;
                }
                MusicReplacerLog.Write("resolve", cue, "invalid", "registered asset is missing/invalid: " + replacement.AssetPath);
            }

            if (hasConfigured && IsUsable(configured.AssetPath))
            {
                assetPath = configured.AssetPath;
                gainDb = configuredGainDb;
                return true;
            }
            return false;
        }

        private bool IsUsable(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (_validated.Contains(path)) return true;
            if (!System.IO.File.Exists(path) || !MusicReplacerConfig.IsSupportedAsset(path)) return false;
            _validated.Add(path);
            return true;
        }
    }
}
