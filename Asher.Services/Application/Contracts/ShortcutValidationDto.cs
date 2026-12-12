namespace Asher.Services.Application.Contracts
{
    /// <summary>Result of validating a keyboard shortcut before it is persisted.</summary>
    public sealed class ShortcutValidationDto
    {
        public bool IsValid { get; set; }
        public string Normalized { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }
}
