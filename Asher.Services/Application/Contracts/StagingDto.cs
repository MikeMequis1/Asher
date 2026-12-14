namespace Asher.Services.Application.Contracts
{
    public sealed class StagingProfileDto
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string SourceInstallationId { get; set; } = string.Empty;
        public string SourcePath { get; set; } = string.Empty;
        public string SourceDistribution { get; set; } = "gog";
        public string RootPath { get; set; } = string.Empty;
        public string WorkingCopyPath { get; set; } = string.Empty;
        public string SavesPath { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string SourceFingerprint { get; set; } = string.Empty;
        public int FileCount { get; set; }
        public long ByteCount { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime LastValidatedAtUtc { get; set; }
        public string LastError { get; set; } = string.Empty;

        /// <summary>Always false in this version: execution stays behind allow_runtime_launch.</summary>
        public bool ExecutionEnabled { get; set; }
        public bool CanLaunch { get; set; }
        public bool IsActive { get; set; }
    }

    public sealed class StagingFolderDto
    {
        public bool Success { get; set; }
        public string Path { get; set; } = string.Empty;
        public string ErrorMessage { get; set; } = string.Empty;
    }

    public sealed class StagingEligibilityDto
    {
        public bool CanCreate { get; set; }
        public string ReasonCode { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }

    public sealed class StagingValidationDto
    {
        public string StagingId { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public bool SourceChanged { get; set; }
        public bool CopyIntact { get; set; }
        public string Message { get; set; } = string.Empty;
        public string Diagnosis { get; set; } = string.Empty;
        public DateTime CheckedAtUtc { get; set; }
        public bool ExecutionEnabled { get; set; }
        public bool FullValidation { get; set; }
        public long DurationMs { get; set; }
        public int FilesChecked { get; set; }
        public long BytesChecked { get; set; }
    }
}


