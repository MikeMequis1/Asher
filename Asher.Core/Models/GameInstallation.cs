namespace Asher.Core.Models
{
    /// <summary>
    /// One registered Dust installation. State (valid/missing/invalid) is derived from disk,
    /// never persisted here.
    /// </summary>
    public sealed class GameInstallation
    {
        public string Id { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string Path { get; set; } = string.Empty;
        public string Distribution { get; set; } = string.Empty;
        public string Version { get; set; } = string.Empty;

        /// <summary>
        /// Asher install state for this game installation: installed | partial | notInstalled.
        /// Reconciliado com o disco pelo catálogo; nunca usado para identificar a distribuição.
        /// </summary>
        public string AsherState { get; set; } = "notInstalled";

        /// <summary>Version of the installed Asher runtime, when readable.</summary>
        public string AsherVersion { get; set; } = string.Empty;

        public DateTime? AddedAtUtc { get; set; }
    }
}
