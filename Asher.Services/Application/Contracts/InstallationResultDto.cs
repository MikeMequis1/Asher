namespace Asher.Services.Application.Contracts
{
    public sealed class InstallationResultDto
    {
        public bool Success { get; init; }
        public string Message { get; init; } = string.Empty;
        public string Details { get; init; } = string.Empty;
        public string GameFolderPath { get; init; } = string.Empty;
        public string? ErrorMessage { get; init; }
        public string? ErrorCode { get; init; }
        public Dictionary<string, string>? ErrorParams { get; init; }
        public string OperationId { get; init; } = string.Empty;
        public string InstallationId { get; init; } = string.Empty;
        public string FailedStage { get; init; } = string.Empty;
        public IReadOnlyList<string> RemovedItems { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> RemainingItems { get; init; } = Array.Empty<string>();
        public bool CanRetry { get; init; }
    }
}
