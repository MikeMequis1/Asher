namespace Asher.ContentPatcher.EffectPoc
{
    /// <summary>Minimal manifest entry used by the Effect PoC; mirrors the future v2 DTO shape.</summary>
    public sealed class EffectReplacementEntry
    {
        public EffectReplacementEntry(string target, string? type, string fromFile, bool enabled = true)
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
