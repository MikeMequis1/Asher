namespace Asher.Core.Models
{
    /// <summary>
    /// Progresso da instalação. <see cref="Code"/> is a stable, localized by the UI identifier;
    /// <see cref="Message"/> and <see cref="Details"/> are the original diagnostic text.
    /// </summary>
    public class InstallationProgress
    {
        public double Percentage { get; set; }
        public string Message { get; set; }
        public string Details { get; set; }

        /// <summary>Stable step code (e.g. <c>install.backup.creating</c>).</summary>
        public string Code { get; set; }

        /// <summary>Values interpolated into the localized message.</summary>
        public Dictionary<string, string> Params { get; set; }
    }
}
