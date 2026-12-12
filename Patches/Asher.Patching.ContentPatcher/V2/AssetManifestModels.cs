using System;
using System.Collections.Generic;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// v2 manifest models. Kept separate from the v1 runtime models so v1 behavior is untouched.
    /// </summary>
    public sealed class AssetManifest
    {
        public int ManifestVersion { get; set; }
        public string Format { get; set; } = "1.0.0";
        public AssetManifestMod Mod { get; set; }
        public List<AssetManifestChange> Changes { get; set; } = new List<AssetManifestChange>();
    }

    public sealed class AssetManifestMod
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
    }

    public sealed class AssetManifestChange
    {
        public string Action { get; set; } = "Load";
        public string Target { get; set; } = string.Empty;
        public string Type { get; set; } = "Texture2D";
        public string FromFile { get; set; } = string.Empty;
        public bool Enabled { get; set; } = true;
        public Dictionary<string, object> Metadata { get; set; }
    }

    public enum ManifestDiagnosticSeverity
    {
        Info,
        Warning,
        Error
    }

    public sealed class ManifestDiagnostic
    {
        public ManifestDiagnostic(ManifestDiagnosticSeverity severity, string code, string message, int index, string target)
        {
            Severity = severity;
            Code = code;
            Message = message;
            Index = index;
            Target = target ?? string.Empty;
        }

        public ManifestDiagnosticSeverity Severity { get; }
        public string Code { get; }
        public string Message { get; }
        public int Index { get; }
        public string Target { get; }
    }

    /// <summary>One accepted (active) replacement entry after parsing and validation.</summary>
    public sealed class AssetReplacementEntry
    {
        public AssetReplacementEntry(
            string target,
            string typeName,
            string fromFile,
            string resolvedFile,
            Dictionary<string, object> metadata,
            int index)
        {
            Target = target;
            TypeName = typeName;
            FromFile = fromFile;
            ResolvedFile = resolvedFile;
            Metadata = metadata;
            Index = index;
        }

        public string Target { get; }
        public string TypeName { get; }
        public string FromFile { get; }
        public string ResolvedFile { get; }
        public Dictionary<string, object> Metadata { get; }
        public int Index { get; }
    }

    public sealed class ManifestParseResult
    {
        public ManifestParseResult(
            int manifestVersion,
            string format,
            AssetManifestMod mod,
            IReadOnlyList<AssetReplacementEntry> entries,
            IReadOnlyList<ManifestDiagnostic> diagnostics)
        {
            ManifestVersion = manifestVersion;
            Format = format ?? string.Empty;
            Mod = mod;
            Entries = entries;
            Diagnostics = diagnostics;
        }

        public int ManifestVersion { get; }
        public string Format { get; }
        public AssetManifestMod Mod { get; }
        public IReadOnlyList<AssetReplacementEntry> Entries { get; }
        public IReadOnlyList<ManifestDiagnostic> Diagnostics { get; }

        public bool HasErrors
        {
            get
            {
                foreach (var diagnostic in Diagnostics)
                {
                    if (diagnostic.Severity == ManifestDiagnosticSeverity.Error) return true;
                }
                return false;
            }
        }
    }
}

