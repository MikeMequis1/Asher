using Asher.SDK.Logging;
using System;
using System.Collections.Generic;
using System.IO;

namespace Asher.Patching.ContentPatcher.V2
{
    internal enum V2ActivationStatus
    {
        NotRequested,
        Activated,
        Failed
    }

    /// <summary>
    /// v2 activation. v2 is opt-in per installation: the presence of
    /// <c>&lt;game&gt;/Asher/patches/content-v2.json</c> selects the v2 path. Otherwise v1 is used
    /// unchanged. When the v2 manifest exists but cannot be parsed or validated, v2 fails closed
    /// (no hooks) instead of silently falling back to the v1 manifest.
    /// </summary>
    internal static class ContentPatcherV2Runtime
    {
        public const string ManifestFileName = "content-v2.json";

        private static readonly object Sync = new object();
        private static readonly IReadOnlyDictionary<string, AssetReplacementEntry> NoEntries =
            new Dictionary<string, AssetReplacementEntry>(StringComparer.OrdinalIgnoreCase);

        private static AssetLoaderRegistry _loaders = new AssetLoaderRegistry();
        private static IReadOnlyDictionary<string, AssetReplacementEntry> _entries = NoEntries;
        private static bool _active;

        public static bool Active
        {
            get
            {
                lock (Sync)
                    return _active;
            }
        }

        public static IAssetLoaderRegistry Loaders => _loaders;

        public static int ReplacementCount
        {
            get
            {
                lock (Sync)
                    return _entries.Count;
            }
        }

        public static V2ActivationStatus TryActivate(string gameFolder)
        {
            lock (Sync)
            {
                _active = false;
                _entries = NoEntries;

                if (string.IsNullOrWhiteSpace(gameFolder))
                {
                    AsherLog.Error("[ContentPatcherV2] Game folder is empty; v2 not activated");
                    return V2ActivationStatus.Failed;
                }

                var patchesRoot = Path.Combine(gameFolder, "Asher", "patches");
                var manifestPath = Path.Combine(patchesRoot, ManifestFileName);
                if (!File.Exists(manifestPath))
                {
                    AsherLog.Info(
                        "[ContentPatcherV2] No '" + ManifestFileName + "'; staying on v1");
                    return V2ActivationStatus.NotRequested;
                }

                var registry = CreateDefaultRegistry(out var registrationError);
                if (registry == null)
                {
                    AsherLog.Error("[ContentPatcherV2] Loader registration failed: " + registrationError);
                    return V2ActivationStatus.Failed;
                }

                string json;
                try
                {
                    json = File.ReadAllText(manifestPath);
                }
                catch (Exception ex)
                {
                    AsherLog.Error(
                        "[ContentPatcherV2] Cannot read '" + manifestPath + "': " + ex.Message);
                    return V2ActivationStatus.Failed;
                }

                var result = AssetManifestParser.Parse(json, patchesRoot, registry);
                LogDiagnostics(result.Diagnostics);

                if (HasFatalDiagnostics(result.Diagnostics))
                {
                    AsherLog.Error(
                        "[ContentPatcherV2] Manifest is invalid; no hooks installed and v1 is not used");
                    return V2ActivationStatus.Failed;
                }

                IReadOnlyList<string> validationErrors;
                if (!registry.TryValidateTypeNames(CollectTypeNames(result.Entries), out validationErrors))
                {
                    foreach (var validationError in validationErrors)
                        AsherLog.Error("[ContentPatcherV2] " + validationError);

                    AsherLog.Error(
                        "[ContentPatcherV2] Loader validation failed; no hooks installed and v1 is not used");
                    return V2ActivationStatus.Failed;
                }

                if (result.Entries.Count == 0)
                {
                    AsherLog.Error(
                        "[ContentPatcherV2] Manifest contains no usable replacement; no hooks installed and v1 is not used");
                    return V2ActivationStatus.Failed;
                }

                var map = new Dictionary<string, AssetReplacementEntry>(StringComparer.OrdinalIgnoreCase);
                foreach (var entry in result.Entries)
                {
                    map[entry.Target] = entry;
                    AsherLog.Info(
                        "[ContentPatcherV2] Manifest target='" + entry.Target +
                        "' type='" + entry.TypeName +
                        "' file='" + Path.GetFileName(entry.ResolvedFile) + "'");
                }

                _loaders = registry;
                _entries = map;
                _active = true;

                AsherLog.Info(
                    "[ContentPatcherV2] Activated with " + map.Count + " replacement(s) from '" +
                    manifestPath + "'");
                return V2ActivationStatus.Activated;
            }
        }

        public static bool TryGetEntry(string assetName, out AssetReplacementEntry entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(assetName))
                return false;

            lock (Sync)
            {
                if (!_active)
                    return false;

                var target = AssetPathPolicy.NormalizeTarget(assetName);
                return _entries.TryGetValue(target, out entry);
            }
        }

        private static AssetLoaderRegistry CreateDefaultRegistry(out string error)
        {
            error = string.Empty;
            var registry = new AssetLoaderRegistry();

            var texture = new Texture2DReplacementLoader(
                context => ContentAssetLoader.TryLoadReplacement(
                    context.ContentManager, context.AssetType, context.FilePath));
            if (!registry.TryRegister(texture, out error))
                return null;

            var song = new SongReplacementLoader(new XnaSongAssetFactory(), new XnaSongPlayback());
            if (!registry.TryRegister(song, out error))
                return null;

            var effect = new EffectReplacementLoader(new XnaEffectAssetFactory());
            if (!registry.TryRegister(effect, out error))
                return null;

            return registry;
        }

        private static List<string> CollectTypeNames(IReadOnlyList<AssetReplacementEntry> entries)
        {
            var names = new List<string>(entries.Count);
            foreach (var entry in entries)
                names.Add(entry.TypeName);
            return names;
        }

        private static bool HasFatalDiagnostics(IReadOnlyList<ManifestDiagnostic> diagnostics)
        {
            foreach (var diagnostic in diagnostics)
            {
                if (diagnostic.Severity != ManifestDiagnosticSeverity.Error)
                    continue;

                if (string.Equals(diagnostic.Code, "manifest_invalid", StringComparison.Ordinal) ||
                    string.Equals(diagnostic.Code, "manifest_version_unsupported", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static void LogDiagnostics(IReadOnlyList<ManifestDiagnostic> diagnostics)
        {
            foreach (var diagnostic in diagnostics)
            {
                var message =
                    "[ContentPatcherV2] " + diagnostic.Code + " (entry " + diagnostic.Index +
                    ", target '" + diagnostic.Target + "'): " + diagnostic.Message;

                switch (diagnostic.Severity)
                {
                    case ManifestDiagnosticSeverity.Error:
                        AsherLog.Error(message);
                        break;
                    case ManifestDiagnosticSeverity.Warning:
                        AsherLog.Warning(message);
                        break;
                    default:
                        AsherLog.Info(message);
                        break;
                }
            }
        }
    }
}
