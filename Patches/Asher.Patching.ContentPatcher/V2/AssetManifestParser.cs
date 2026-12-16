using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// Parses a v2 (or v1) content manifest into validated replacement entries. Invalid entries are
    /// rejected individually; one bad entry never discards the valid ones.
    /// </summary>
    public static class AssetManifestParser
    {
        public const string DefaultTypeName = "Texture2D";
        public const int SupportedVersion = 2;

        public static ManifestParseResult Parse(
            string json,
            string patchesRoot,
            IAssetLoaderRegistry loaders = null,
            bool requireExistingFile = true)
        {
            var diagnostics = new List<ManifestDiagnostic>();
            var accepted = new List<AssetReplacementEntry>();

            AssetManifest manifest;
            try
            {
                var serializer = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                manifest = serializer.Deserialize<AssetManifest>(json ?? string.Empty);
            }
            catch (Exception ex)
            {
                diagnostics.Add(new ManifestDiagnostic(
                    ManifestDiagnosticSeverity.Error, "manifest_invalid",
                    "manifest could not be parsed: " + ex.GetType().Name, -1, string.Empty));
                return new ManifestParseResult(0, string.Empty, null, accepted, diagnostics);
            }

            if (manifest == null)
            {
                diagnostics.Add(new ManifestDiagnostic(
                    ManifestDiagnosticSeverity.Error, "manifest_invalid", "manifest is empty", -1, string.Empty));
                return new ManifestParseResult(0, string.Empty, null, accepted, diagnostics);
            }

            var version = manifest.ManifestVersion;
            if (version == 0) version = 1;
            if (version < 1 || version > SupportedVersion)
            {
                diagnostics.Add(new ManifestDiagnostic(
                    ManifestDiagnosticSeverity.Error, "manifest_version_unsupported",
                    "unsupported manifestVersion '" + version + "'", -1, string.Empty));
                return new ManifestParseResult(version, manifest.Format, manifest.Mod, accepted, diagnostics);
            }

            var changes = manifest.Changes ?? new List<AssetManifestChange>();
            for (var index = 0; index < changes.Count; index++)
            {
                var change = changes[index];
                if (change == null)
                {
                    diagnostics.Add(new ManifestDiagnostic(
                        ManifestDiagnosticSeverity.Error, "entry_invalid", "entry is null", index, string.Empty));
                    continue;
                }

                if (!change.Enabled)
                {
                    diagnostics.Add(new ManifestDiagnostic(
                        ManifestDiagnosticSeverity.Info, "entry_disabled", "entry is disabled", index, change.Target));
                    continue;
                }

                if (!string.Equals(change.Action, "Load", StringComparison.OrdinalIgnoreCase))
                {
                    diagnostics.Add(new ManifestDiagnostic(
                        ManifestDiagnosticSeverity.Error, "action_unsupported",
                        "unsupported action '" + change.Action + "'", index, change.Target));
                    continue;
                }

                string target;
                string targetError;
                if (!AssetPathPolicy.TryValidateTarget(change.Target, out target, out targetError))
                {
                    diagnostics.Add(new ManifestDiagnostic(
                        ManifestDiagnosticSeverity.Error, "target_invalid", targetError, index, change.Target));
                    continue;
                }

                string resolvedFile;
                try
                {
                    resolvedFile = AssetPathPolicy.ResolveAssetFile(patchesRoot, change.FromFile);
                }
                catch (AssetPathException ex)
                {
                    diagnostics.Add(new ManifestDiagnostic(
                        ManifestDiagnosticSeverity.Error, "file_invalid", ex.Message, index, change.Target));
                    continue;
                }

                if (requireExistingFile && !File.Exists(resolvedFile))
                {
                    diagnostics.Add(new ManifestDiagnostic(
                        ManifestDiagnosticSeverity.Error, "file_missing",
                        "replacement file not found", index, change.Target));
                    continue;
                }

                var typeName = string.IsNullOrWhiteSpace(change.Type) ? DefaultTypeName : change.Type.Trim();
                if (loaders != null && loaders.ResolveByTypeName(typeName) == null)
                {
                    diagnostics.Add(new ManifestDiagnostic(
                        ManifestDiagnosticSeverity.Error, "type_unknown",
                        "no loader registered for type '" + typeName + "'", index, change.Target));
                    continue;
                }

                var duplicate = accepted.FindIndex(e =>
                    string.Equals(e.Target, target, StringComparison.OrdinalIgnoreCase));
                if (duplicate >= 0)
                {
                    diagnostics.Add(new ManifestDiagnostic(
                        ManifestDiagnosticSeverity.Warning, "duplicate_target",
                        "target appears more than once; the last enabled entry wins", index, target));
                    accepted.RemoveAt(duplicate);
                }

                accepted.Add(new AssetReplacementEntry(
                    target,
                    typeName,
                    change.FromFile ?? string.Empty,
                    resolvedFile,
                    AssetMetadata.Normalize(change.Metadata),
                    index));
            }

            return new ManifestParseResult(version, manifest.Format, manifest.Mod, accepted, diagnostics);
        }
    }
}


