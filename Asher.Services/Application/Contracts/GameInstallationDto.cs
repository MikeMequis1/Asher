namespace Asher.Services.Application.Contracts
{
    /// <summary>
    /// One registered installation as seen by the frontend. Availability is camelCase:
    /// valid | incomplete | unavailable | invalid.
    /// </summary>
    public sealed class GameInstallationDto
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string Distribution { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;
        public DateTime? AddedAtUtc { get; set; }
        public bool IsActive { get; set; }
        public string Availability { get; set; } = "invalid";
        public bool AsherInstalled { get; set; }
        public bool CanUninstall { get; set; }
        public bool CanRestore { get; set; }
        public string AsherState { get; set; } = "notInstalled";
        public string AsherVersion { get; set; } = string.Empty;
    }
}
