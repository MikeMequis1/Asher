namespace Asher.Services.ContentPatcher
{
    /// <summary>
    /// Domain view of a configured content replacement, surface-level only.
    /// </summary>
    public sealed class ContentReplacement
    {
        public string Target { get; init; } = string.Empty;
        public string FromFile { get; init; } = string.Empty;
        public bool IsEnabled { get; init; }
    }
}
