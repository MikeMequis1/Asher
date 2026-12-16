namespace Asher.SDK.Session
{
    /// <summary>
    /// Implemented by the active session state provider.
    /// </summary>
    public interface ISessionStateSource
    {
        bool TryGetSnapshot(out SessionSnapshot snapshot);
    }
}
