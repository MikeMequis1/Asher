using System;
using System.IO;
using System.Threading;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Temporarily changes the process working directory and restores it on dispose.
    /// Process-wide by nature: entry is serialized, so two scopes never overlap, and the previous
    /// directory is restored on every exit path (including exceptions thrown inside the scope).
    /// </summary>
    public sealed class CurrentDirectoryScope : IDisposable
    {
        private static readonly object Sync = new object();

        private readonly string _previous;
        private bool _entered;
        private bool _disposed;

        private CurrentDirectoryScope(string path)
        {
            Monitor.Enter(Sync);
            try
            {
                _previous = Directory.GetCurrentDirectory();
                Directory.SetCurrentDirectory(path);
                _entered = true;
            }
            finally
            {
                if (!_entered) Monitor.Exit(Sync);
            }
        }

        public static CurrentDirectoryScope Enter(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("path is required", "path");
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException(path);
            return new CurrentDirectoryScope(path);
        }

        public string PreviousDirectory
        {
            get { return _previous; }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try
            {
                if (_entered)
                {
                    Directory.SetCurrentDirectory(_previous);
                }
            }
            finally
            {
                if (_entered) Monitor.Exit(Sync);
            }
        }
    }
}

