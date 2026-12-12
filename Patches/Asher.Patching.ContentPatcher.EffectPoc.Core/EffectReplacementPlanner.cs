using System;
using System.IO;

namespace Asher.ContentPatcher.EffectPoc
{
    public sealed class EffectReplacementPlan
    {
        internal EffectReplacementPlan(
            string target,
            ReplacementType type,
            string fullPath,
            EffectTargetContract? contract,
            bool enabled)
        {
            Target = target;
            Type = type;
            FullPath = fullPath;
            Contract = contract;
            Enabled = enabled;
        }

        public string Target { get; }
        public ReplacementType Type { get; }
        public string FullPath { get; }
        public EffectTargetContract? Contract { get; }
        public bool Enabled { get; }
    }

    public static class EffectReplacementPlanner
    {
        /// <summary>
        /// Validates a manifest entry against the Effect PoC rules. A missing Type means Texture2D
        /// for v1 back-compat; the PoC only serves Effect entries.
        /// </summary>
        public static bool TryCreate(
            string patchesRoot,
            EffectReplacementEntry entry,
            out EffectReplacementPlan? plan,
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

            if (!ReplacementTypeParser.TryParse(entry.Type, out var type))
            {
                error = "unknown replacement type '" + entry.Type + "'";
                return false;
            }

            if (!TryResolvePath(patchesRoot, entry.FromFile, out var fullPath, out error))
                return false;

            if (type == ReplacementType.Effect)
            {
                if (!string.Equals(Path.GetExtension(fullPath), ".fxo", StringComparison.OrdinalIgnoreCase))
                {
                    error = "Effect PoC accepts .fxo files only";
                    return false;
                }

                var contract = EffectTargetContract.For(target);
                if (contract == null)
                {
                    error = "unknown Effect target '" + target + "'";
                    return false;
                }

                if (!File.Exists(fullPath))
                {
                    error = "file not found: " + fullPath;
                    return false;
                }

                plan = new EffectReplacementPlan(target, type, fullPath, contract, entry.Enabled);
                return true;
            }

            // Texture2D is accepted only to prove v1 back-compat; the Effect PoC never serves it.
            var extension = Path.GetExtension(fullPath);
            if (!string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(extension, ".bmp", StringComparison.OrdinalIgnoreCase))
            {
                error = "Texture2D requires an image file";
                return false;
            }

            if (!File.Exists(fullPath))
            {
                error = "file not found: " + fullPath;
                return false;
            }

            plan = new EffectReplacementPlan(target, type, fullPath, null, entry.Enabled);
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
