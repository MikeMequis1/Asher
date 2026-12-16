namespace Asher.Services.Application
{
    public sealed class OperationResult
    {
        public bool Success { get; init; }
        public string? ErrorMessage { get; init; }
        public string? ErrorCode { get; init; }
        public IReadOnlyDictionary<string, string>? ErrorParams { get; init; }

        public static OperationResult Succeeded() => new() { Success = true };

        public static OperationResult Failed(
            string? errorMessage,
            string? errorCode = null,
            IReadOnlyDictionary<string, string>? errorParams = null) =>
            new()
            {
                Success = false,
                ErrorMessage = errorMessage,
                ErrorCode = errorCode,
                ErrorParams = errorParams
            };
    }
}
