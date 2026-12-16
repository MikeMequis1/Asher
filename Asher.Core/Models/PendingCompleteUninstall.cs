namespace Asher.Core.Models
{
    /// <summary>
    /// Persisted state of an in-progress or failed complete uninstall. It captures the target
    /// installation and operation identifiers so a retry can never be redirected to whichever
    /// installation happens to be active later.
    /// </summary>
    public sealed class PendingCompleteUninstall
    {
        public string OperationId { get; set; } = string.Empty;
        public string InstallationId { get; set; } = string.Empty;
        public string GameFolderPath { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>uninstalling | cleanup_failed</summary>
        public string State { get; set; } = "uninstalling";

        public string FailedStage { get; set; } = string.Empty;
        public string LastError { get; set; } = string.Empty;
        public List<string> RemovedItems { get; set; } = new();
        public List<string> RemainingItems { get; set; } = new();
        public DateTime StartedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
        public bool CanRetry { get; set; } = true;
    }
}
