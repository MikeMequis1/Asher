namespace Asher.ContentPatcher.SongPoc
{
    /// <summary>Minimal manifest entry used by the Song PoC.</summary>
    public sealed class SongReplacementEntry
    {
        public SongReplacementEntry(string target, string? type, string fromFile, bool enabled = true)
        {
            Target = target ?? string.Empty;
            Type = type;
            FromFile = fromFile ?? string.Empty;
            Enabled = enabled;
        }

        public string Target { get; }
        public string? Type { get; }
        public string FromFile { get; }
        public bool Enabled { get; }
    }
}
