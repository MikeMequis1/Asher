namespace Asher.Services.Application.Contracts
{
    public sealed class ContentPatcherStateDto
    {
        public bool V1ManifestPresent { get; set; }
        public bool V2ManifestPresent { get; set; }
        public bool V2Active { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}
