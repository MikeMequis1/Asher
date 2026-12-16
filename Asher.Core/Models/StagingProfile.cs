namespace Asher.Core.Models
{
    /// <summary>
    /// Persistent staging profile derived from a GOG installation. Separate from the installation
    /// catalog on purpose: a staging is a derived copy with its own working directory, runtime,
    /// mods, configuration, logs and saves.
    /// </summary>
    public sealed class StagingProfile
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string SourceInstallationId { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public string SourceDistribution { get; set; } = "gog";
        public string RootPath { get; set; } = string.Empty;
        public string WorkingCopyPath { get; set; } = string.Empty;
        public string SavesPath { get; set; } = string.Empty;

        /// <summary>creating | ready | outdated | incomplete | corrupted | failed | running</summary>
        public string Status { get; set; } = "creating";

        public string SourceFingerprint { get; set; } = string.Empty;

        /// <summary>Policy version of the source fingerprint (2 excludes runtime-managed config).</summary>
        public int FingerprintVersion { get; set; }
        public string WorkingCopyFingerprint { get; set; } = string.Empty;

        public int FileCount { get; set; }
        public long ByteCount { get; set; }
        public int SourceFileCount { get; set; }
        public long SourceByteCount { get; set; }

        /// <summary>SHA-256 of the critical files in the working copy, keyed by relative path.</summary>
        public Dictionary<string, string> CriticalHashes { get; set; } = new();

        public DateTime CreatedAtUtc { get; set; }
        public DateTime LastValidatedAtUtc { get; set; }
        public DateTime LastFullValidationUtc { get; set; }
        public int HashManifestVersion { get; set; }
        public string LastError { get; set; } = string.Empty;

        /// <summary>Legacy execution-gate flag; launchability is derived from Status.</summary>
        public bool ExecutionEnabled { get; set; }

        /// <summary>
        /// Legacy active-profile marker: newest created/rebuilt profile is active. Launch is
        /// explicit per staging profile and does not change the catalog's active installation.
        /// </summary>
        public bool IsActive { get; set; } = true;
    }

    /// <summary>Eligibility of an installation for staging creation.</summary>
    public sealed class StagingEligibility
    {
        public bool CanCreate { get; set; }
        public string ReasonCode { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }

    /// <summary>Result of validating an existing staging profile.</summary>
    public sealed class StagingValidation
    {
        public string StagingId { get; set; } = string.Empty;
        /// <summary>ready | outdated | incomplete | corrupted | failed | missing</summary>
        public string Status { get; set; } = "missing";
        public bool SourceChanged { get; set; }
        public bool CopyIntact { get; set; }
        public string Message { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty;
        public DateTime CheckedAtUtc { get; set; }
        public bool FullValidation { get; set; }
        public long DurationMs { get; set; }
        public int FilesChecked { get; set; }
        public long BytesChecked { get; set; }
    }
}





