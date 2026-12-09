namespace Asher.Patching.RichPresence
{
    /// <summary>Normalized presence payload, independent of any platform library.</summary>
    public sealed class PresenceActivity
    {
        public PresenceActivity(string details, string? state, System.DateTimeOffset? startTimestamp)
        {
            Details = details ?? string.Empty;
            State = state ?? string.Empty;
            StartTimestamp = startTimestamp;
        }

        public string Details { get; }
        public string State { get; }
        public System.DateTimeOffset? StartTimestamp { get; }

        /// <summary>Stable identity used for deduplication. The start timestamp is presentation data,
        /// not identity, so it does not cause a send on every poll.</summary>
        public string Key => Details + "\n" + State;
    }
}
