namespace Asher.Patching.RichPresence
{
    /// <summary>Platform adapter contract. Implementations own their connection lifecycle.</summary>
    public interface IPresenceTransport
    {
        bool IsConnected { get; }
        bool Connect();
        void Disconnect();
        PresenceSendResult Send(PresenceActivity activity);
    }
}
