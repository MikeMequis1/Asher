using System;
using System.Threading;

namespace Asher.Runtime.Staging
{
    public sealed class StagingLaunchContext
    {
        public StagingLaunchContext(StagingSession session, string workingCopyPath, string[] arguments)
        {
            Session = session;
            WorkingCopyPath = workingCopyPath;
            Arguments = arguments ?? new string[0];
        }

        public StagingSession Session { get; private set; }
        public string WorkingCopyPath { get; private set; }
        public string[] Arguments { get; private set; }
    }

    public sealed class GameEntryResult
    {
        private GameEntryResult(bool success, string detail)
        {
            Success = success;
            Detail = detail ?? string.Empty;
        }

        public bool Success { get; private set; }
        public string Detail { get; private set; }

        public static GameEntryResult Ok(string detail) { return new GameEntryResult(true, detail); }
        public static GameEntryResult Fail(string detail) { return new GameEntryResult(false, detail); }
    }

    /// <summary>
    /// In-process game entry point. The real implementation loads and invokes the game inside the
    /// same process that installed the staging hooks; tests use synthetic implementations.
    /// </summary>
    public interface IGameEntryPoint
    {
        string Name { get; }
        GameEntryResult Run(StagingLaunchContext context);
    }

    public enum StagingLaunchStatus
    {
        Disabled,
        Prepared,
        Blocked,
        Completed,
        Failed
    }

    public sealed class StagingLaunchResult
    {
        public StagingLaunchStatus Status { get; set; }
        public bool ShowUi { get; set; } = true;
        public string Message { get; set; }
        public StagingRunResult Run { get; set; }
        public GameEntryResult Entry { get; set; }

        public static StagingLaunchResult Disabled()
        {
            return new StagingLaunchResult { Status = StagingLaunchStatus.Disabled, Message = "staging disabled" };
        }
    }

    /// <summary>Additional Asher-only session lock. Never reuses the game's global mutex name.</summary>
    public interface IStagingSessionLock : IDisposable
    {
        string Name { get; }
        bool TryAcquire(out string detail);
    }

    public sealed class NamedMutexSessionLock : IStagingSessionLock
    {
        public const string DefaultName = @"Global\Asher.Staging.Session";

        private readonly string _name;
        private Mutex _mutex;
        private bool _held;

        public NamedMutexSessionLock(string name = null)
        {
            _name = string.IsNullOrWhiteSpace(name) ? DefaultName : name;
        }

        public string Name { get { return _name; } }

        public bool TryAcquire(out string detail)
        {
            detail = string.Empty;
            try
            {
                _mutex = new Mutex(false, _name);
                _held = _mutex.WaitOne(0);
                if (!_held)
                {
                    detail = "another Asher staging session holds " + _name;
                }
                return _held;
            }
            catch (Exception ex)
            {
                detail = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }

        public void Dispose()
        {
            if (_mutex == null) return;
            try
            {
                if (_held) _mutex.ReleaseMutex();
            }
            catch
            {
            }
            _mutex.Dispose();
            _mutex = null;
            _held = false;
        }
    }
}
