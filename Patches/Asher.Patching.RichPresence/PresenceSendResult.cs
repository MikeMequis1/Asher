namespace Asher.Patching.RichPresence
{
    public enum PresenceSendStatus
    {
        Sent,
        Rejected,
        TransportFailure,
        NotConnected
    }

    /// <summary>Result of one SET_ACTIVITY attempt, so callers can tell rejection from a pipe failure.</summary>
    public readonly struct PresenceSendResult
    {
        private PresenceSendResult(PresenceSendStatus status, string? error)
        {
            Status = status;
            Error = error;
        }

        public PresenceSendStatus Status { get; }
        public string? Error { get; }
        public bool Success => Status == PresenceSendStatus.Sent;

        public static PresenceSendResult Sent() => new(PresenceSendStatus.Sent, null);
        public static PresenceSendResult Rejected(string? error) => new(PresenceSendStatus.Rejected, error);
        public static PresenceSendResult TransportFailure(string? error) => new(PresenceSendStatus.TransportFailure, error);
        public static PresenceSendResult NotConnected() => new(PresenceSendStatus.NotConnected, "not connected");
    }
}
