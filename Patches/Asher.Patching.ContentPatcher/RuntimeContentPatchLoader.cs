using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;
using Asher.SDK.Logging;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// net472-compatible content.json loader (no netstandard / Newtonsoft dependency).
    /// Must mirror <c>Asher.Services.ContentPatcher.ContentPatchStore</c> on the manager side.
    /// </summary>
    internal static class RuntimeContentPatchLoader
    {
        public const string ConfigFileName = "content.json";
        public const string AssetsFolderName = "assets";

        public static string GetPatchesFolder(string gameFolder) =>
            Path.Combine(gameFolder, "Asher", "patches");

        public static RuntimeContentPatchConfig Load(string gameFolder)
        {
            var configPath = Path.Combine(GetPatchesFolder(gameFolder), ConfigFileName);
            if (!File.Exists(configPath))
                return new RuntimeContentPatchConfig();

            try
            {
                var json = File.ReadAllText(configPath);
                var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                return serializer.Deserialize<RuntimeContentPatchConfig>(json)
                    ?? new RuntimeContentPatchConfig();
            }
            catch (Exception ex)
            {
                AsherLog.Warning($"[ContentPatcher] Failed to parse {configPath}: {ex.Message}");
                return new RuntimeContentPatchConfig();
            }
        }

        public static string ResolveAssetPath(string gameFolder, string fromFile)
        {
            var patchesFolder = Path.GetFullPath(GetPatchesFolder(gameFolder));
            var relative = fromFile.Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar)
                .TrimStart(Path.DirectorySeparatorChar);

            var resolved = Path.GetFullPath(Path.Combine(patchesFolder, relative));
            var root = patchesFolder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            if (!resolved.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Asset path escapes the patches folder: {fromFile}");
            if (ContainsReparsePoint(patchesFolder, resolved))
                throw new InvalidOperationException($"Asset path contains a symbolic link or junction: {fromFile}");

            return resolved;
        }

        private static bool ContainsReparsePoint(string root, string candidate)
        {
            var normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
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

        public static string NormalizeTarget(string target)
        {
            if (string.IsNullOrWhiteSpace(target))
                return string.Empty;

            var normalized = target.Trim()
                .Replace('\\', '/')
                .TrimStart('/');

            if (normalized.StartsWith("Content/", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring("Content/".Length);

            if (normalized.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring(0, normalized.Length - 4);

            return normalized;
        }

        public static IReadOnlyDictionary<string, RuntimeContentPatchEntry> BuildReplacementMap(
            RuntimeContentPatchConfig? config)
        {
            var map = new Dictionary<string, RuntimeContentPatchEntry>(StringComparer.OrdinalIgnoreCase);

            if (config?.Changes == null)
                return map;

            foreach (var entry in config.Changes)
            {
                if (entry == null || !entry.Enabled)
                    continue;

                if (!string.Equals(entry.Action, "Load", StringComparison.OrdinalIgnoreCase))
                    continue;

                var target = NormalizeTarget(entry.Target);
                if (string.IsNullOrEmpty(target) || string.IsNullOrWhiteSpace(entry.FromFile))
                    continue;

                map[target] = entry;
            }

            return map;
        }
    }
}
