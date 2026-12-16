namespace Asher.Services.Application.Contracts
{
    public sealed class PendingUninstallDto
    {
        public string OperationId { get; init; } = string.Empty;
        public string InstallationId { get; init; } = string.Empty;
        public string GameFolderPath { get; init; } = string.Empty;
        public string DisplayName { get; init; } = string.Empty;
        public string State { get; init; } = string.Empty;
        public string FailedStage { get; init; } = string.Empty;
        public string LastError { get; init; } = string.Empty;
        public IReadOnlyList<string> RemovedItems { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> RemainingItems { get; init; } = Array.Empty<string>();
        public DateTime StartedAtUtc { get; init; }
        public DateTime UpdatedAtUtc { get; init; }
        public bool CanRetry { get; init; }
    }
}
