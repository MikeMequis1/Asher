using Asher.SDK.Logging;
using System;
using System.Collections.Generic;
using System.IO;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// Holds the loaded replacement map for the current game process. Populated once
    /// when the patch is applied; read on every asset load.
    /// </summary>
    internal static class ContentPatchRegistry
    {
        private static readonly object Sync = new object();
        private static string _gameFolder = string.Empty;
        private static IReadOnlyDictionary<string, RuntimeContentPatchEntry> _replacements =
            new Dictionary<string, RuntimeContentPatchEntry>(StringComparer.OrdinalIgnoreCase);

        public static void Initialize(string gameFolder)
        {
            lock (Sync)
            {
                _gameFolder = gameFolder;
                Reload();
            }
        }

        public static void Reload()
        {
            lock (Sync)
            {
                if (string.IsNullOrWhiteSpace(_gameFolder))
                    return;

                var config = RuntimeContentPatchLoader.Load(_gameFolder);
                _replacements = RuntimeContentPatchLoader.BuildReplacementMap(config);
                AsherLog.Info(
                    $"[ContentPatcher] Loaded {_replacements.Count} replacement(s) from " +
                    $"'{RuntimeContentPatchLoader.GetPatchesFolder(_gameFolder)}'");
            }
        }

        public static int ReplacementCount
        {
            get
            {
                lock (Sync)
                    return _replacements.Count;
            }
        }

        public static bool TryGetReplacement(string assetName, out RuntimeContentPatchEntry? entry, out string assetPath)
        {
            entry = null;
            assetPath = string.Empty;

            lock (Sync)
            {
                if (string.IsNullOrWhiteSpace(_gameFolder) || string.IsNullOrWhiteSpace(assetName))
                    return false;

                var target = RuntimeContentPatchLoader.NormalizeTarget(assetName);
                if (!_replacements.TryGetValue(target, out entry))
                    return false;

                assetPath = RuntimeContentPatchLoader.ResolveAssetPath(_gameFolder, entry.FromFile);
                if (!File.Exists(assetPath))
                {
                    AsherLog.Warning($"[ContentPatcher] Replacement file missing: {assetPath}");
                    return false;
                }

                return true;
            }
        }
    }
}
