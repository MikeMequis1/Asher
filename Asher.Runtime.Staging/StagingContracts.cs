using System.Collections.Generic;

namespace Asher.Runtime.Staging
{
    public static class StagingLaunchEnvironment
    {
        public const string SavesRootVariable = "ASHER_STAGING_SAVES_ROOT";
    }

    public interface IStagingLog
    {
        void Info(string message);
        void Warn(string message);
        void Error(string message);
    }

    /// <summary>Result of anything that can succeed or report a reason.</summary>
    public sealed class StagingOperationResult
    {
        private StagingOperationResult(bool success, string detail)
        {
            Success = success;
            Detail = detail ?? string.Empty;
        }

        public bool Success { get; private set; }
        public string Detail { get; private set; }

        public static StagingOperationResult Ok(string detail)
        {
            return new StagingOperationResult(true, detail);
        }

        public static StagingOperationResult Fail(string detail)
        {
            return new StagingOperationResult(false, detail);
        }
    }

    public sealed class StorageProbeResult
    {
        public StorageProbeResult(bool success, string resolvedPath, string detail)
        {
            Success = success;
            ResolvedPath = resolvedPath ?? string.Empty;
            Detail = detail ?? string.Empty;
        }

        public bool Success { get; private set; }
        public string ResolvedPath { get; private set; }
        public string Detail { get; private set; }
    }

    /// <summary>
    /// Redirects the XNA storage container root. Implemented by the Harmony-based redirector in
    /// production and by fakes in tests.
    /// </summary>
    public interface IStorageRedirector
    {
        bool IsInstalled { get; }
        StagingOperationResult Install(string stagingSavesRoot);
        StorageProbeResult Probe(string stagingSavesRoot);
        void Uninstall();
    }

    public enum DustInstanceState
    {
        Absent,
        Present,
        Unknown
    }

    /// <summary>Non-invasive concurrency probe. Never creates or acquires the real mutex.</summary>
    public interface IDustInstanceProbe
    {
        DustInstanceState Probe();
        string Detail { get; }
    }

    public enum WriteGuardMode
    {
        AuditAndBlock
    }

    /// <summary>
    /// Complementary write guard. Audit mode records every decision and blocks writes outside the
    /// allowlist. It is not an isolation boundary.
    /// </summary>
    public interface IWriteGuard
    {
        bool IsInstalled { get; }
        WriteGuardMode Mode { get; }
        StagingOperationResult Install(IReadOnlyList<string> allowRoots, string logPath);
        void Uninstall();
    }

    public sealed class SeedFileSpec
    {
        public SeedFileSpec(string sourcePath, string fileName)
        {
            SourcePath = sourcePath;
            FileName = fileName;
        }

        public string SourcePath { get; private set; }
        /// <summary>File name inside the container root (for example "Settings.sav").</summary>
        public string FileName { get; private set; }
    }

    public sealed class StagingSession
    {
        public StagingSession(StagingLayout layout, SessionManifest manifest)
        {
            Layout = layout;
            Manifest = manifest;
        }

        public StagingLayout Layout { get; private set; }
        public SessionManifest Manifest { get; private set; }
        public StagingSessionState State
        {
            get { return Manifest.Status; }
        }
    }

    public enum StagingRunStatus
    {
        Disabled,
        Prepared,
        Aborted,
        Failed
    }

    public sealed class StagingRunResult
    {
        public StagingRunStatus Status { get; private set; }
        public string Message { get; private set; }
        public StagingLayout Layout { get; private set; }
        public StagingSession Session { get; private set; }
        public DustInstanceState MutexState { get; private set; }
        public bool HookInstalled { get; private set; }
        public bool GuardInstalled { get; private set; }
        /// <summary>Always false: this phase never launches the game.</summary>
        public bool GameStarted { get; private set; }

        public static StagingRunResult Disabled()
        {
            return new StagingRunResult { Status = StagingRunStatus.Disabled, Message = "staging disabled" };
        }

        public static StagingRunResult Aborted(string message, DustInstanceState state)
        {
            return new StagingRunResult
            {
                Status = StagingRunStatus.Aborted,
                Message = message,
                MutexState = state
            };
        }

        public static StagingRunResult Failed(string message, DustInstanceState state)
        {
            return Failed(message, state, null);
        }

        public static StagingRunResult Failed(string message, DustInstanceState state, StagingLayout layout)
        {
            return new StagingRunResult
            {
                Status = StagingRunStatus.Failed,
                Message = message,
                MutexState = state,
                Layout = layout
            };
        }

        public static StagingRunResult Prepared(
            StagingSession session,
            DustInstanceState state,
            bool hookInstalled,
            bool guardInstalled)
        {
            return new StagingRunResult
            {
                Status = StagingRunStatus.Prepared,
                Message = "session prepared: " + session.Layout.SessionId,
                Layout = session.Layout,
                Session = session,
                MutexState = state,
                HookInstalled = hookInstalled,
                GuardInstalled = guardInstalled,
                GameStarted = false
            };
        }
    }
}
