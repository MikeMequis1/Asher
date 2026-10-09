namespace Asher.Services.Application.Contracts
{
    public sealed class ContentReplacementDto
    {
        public string Target { get; set; } = string.Empty;
        public string FromFile { get; set; } = string.Empty;
        public bool IsEnabled { get; set; }
    }
}
