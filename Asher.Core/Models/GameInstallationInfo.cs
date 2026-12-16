namespace Asher.Core.Models
{
    /// <summary>
    /// Registered installation plus state derived from the current disk.
    /// </summary>
    public sealed class GameInstallationInfo
    {
        public GameInstallation Installation { get; set; } = new();
        public bool IsActive { get; set; }
        public GameInstallationAvailability Availability { get; set; }
        public bool AsherInstalled { get; set; }
        public bool CanUninstall { get; set; }
        public bool CanRestore { get; set; }
    }
}
