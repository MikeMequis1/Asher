namespace Asher.Services.Installations
{
    /// <summary>
    /// One-slot gate for operations that must not overlap: install/uninstall holds it, catalog
    /// mutations and active-selection changes refuse to run while it is held.
    /// </summary>
    public sealed class OperationGate
    {
        private int _active;

        public bool IsBusy => Volatile.Read(ref _active) != 0;

        public bool TryEnter() => Interlocked.CompareExchange(ref _active, 1, 0) == 0;

        public void Exit() => Interlocked.Exchange(ref _active, 0);
    }
}
