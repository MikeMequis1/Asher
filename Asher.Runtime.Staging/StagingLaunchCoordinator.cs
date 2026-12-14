using System;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Keeps a prepared session alive for the in-process game run. The preparation is done by
    /// <see cref="StagingRunner"/>; this coordinator owns the launch gate, the second concurrency
    /// check, the working-directory scope and the terminal session state.
    /// </summary>
    public sealed class StagingLaunchCoordinator
    {
        private readonly StagingRunner _runner;
        private readonly StagingOptions _options;
        private readonly IDustInstanceProbe _instanceProbe;
        private readonly IGameEntryPoint _entryPoint;
        private readonly IStagingLog _log;
        private readonly Func<IStagingSessionLock> _sessionLockFactory;

        public StagingLaunchCoordinator(
            StagingRunner runner,
            StagingOptions options,
            IDustInstanceProbe instanceProbe,
            IGameEntryPoint entryPoint,
            IStagingLog log,
            Func<IStagingSessionLock> sessionLockFactory = null)
        {
            _runner = runner ?? throw new ArgumentNullException("runner");
            _options = options ?? throw new ArgumentNullException("options");
            _instanceProbe = instanceProbe ?? throw new ArgumentNullException("instanceProbe");
            _entryPoint = entryPoint ?? throw new ArgumentNullException("entryPoint");
            _log = log ?? new NullStagingLog();
            _sessionLockFactory = sessionLockFactory ?? (() => new NamedMutexSessionLock());
        }

        public StagingLaunchResult Run(string[] arguments)
        {
            IStagingSessionLock sessionLock = null;
            if (_options.AllowRuntimeLaunch)
            {
                sessionLock = _sessionLockFactory();
                string lockDetail;
                if (!sessionLock.TryAcquire(out lockDetail))
                {
                    sessionLock.Dispose();
                    _log.Warn("[staging] session lock busy: " + lockDetail);
                    return new StagingLaunchResult
                    {
                        Status = StagingLaunchStatus.Blocked,
                        Message = lockDetail
                    };
                }
            }

            try
            {
                // Prepare under the same lock so another process cannot mark this session orphaned
                // between preparation and launch.
                var prepared = _runner.Run();
                if (prepared.Status == StagingRunStatus.Disabled)
                {
                    return StagingLaunchResult.Disabled();
                }
                if (prepared.Status != StagingRunStatus.Prepared || prepared.Session == null)
                {
                    return new StagingLaunchResult
                    {
                        Status = StagingLaunchStatus.Failed,
                        Message = prepared.Message,
                        Run = prepared
                    };
                }

                var session = prepared.Session;

                if (!_options.AllowRuntimeLaunch)
                {
                    // Required default: prepare the session and stop before any game code.
                    session.Manifest.Set("launch_gate", "disabled");
                    session.Manifest.Save(session.Layout.ManifestPath);
                    _log.Info("[staging] launch gate disabled; session prepared and stopped");
                    return new StagingLaunchResult
                    {
                        Status = StagingLaunchStatus.Prepared,
                        Message = "session prepared; runtime launch gate is disabled",
                        Run = prepared
                    };
                }

                // Second, non-invasive concurrency check immediately before launching.
                var mutexState = _instanceProbe.Probe();
                session.Manifest.Set("launch_gate", "enabled");
                session.Manifest.Set("launch_mutex", mutexState.ToString().ToLowerInvariant());
                session.Manifest.Set("launch_mutex_checked_utc", DateTime.UtcNow.ToString("o"));
                session.Manifest.Save(session.Layout.ManifestPath);

                if (mutexState != DustInstanceState.Absent)
                {
                    _runner.Close(session, "launch-mutex-" + mutexState.ToString().ToLowerInvariant());
                    return new StagingLaunchResult
                    {
                        Status = StagingLaunchStatus.Blocked,
                        Message = "Dust mutex state blocks launch: " + mutexState + " (" + (_instanceProbe.Detail ?? "unknown") + ")",
                        Run = prepared
                    };
                }

                GameEntryResult entryResult = null;
                Exception failure = null;
                try
                {
                    // Working directory is process-wide: scoped, serialized and always restored.
                    using (CurrentDirectoryScope.Enter(session.Layout.GameCopyPath))
                    {
                        entryResult = _entryPoint.Run(new StagingLaunchContext(session, session.Layout.GameCopyPath, arguments));
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }

                if (failure != null)
                {
                    session.Manifest.Set("entry", _entryPoint.Name);
                    session.Manifest.Set("error", failure.GetType().Name + ": " + failure.Message);
                    _runner.Close(session, "entry-exception");
                    _log.Error("[staging] game entry threw: " + failure.Message);
                    return new StagingLaunchResult
                    {
                        Status = StagingLaunchStatus.Failed,
                        Message = failure.GetType().Name + ": " + failure.Message,
                        Run = prepared
                    };
                }

                session.Manifest.Set("entry", _entryPoint.Name);
                session.Manifest.Set("entry_status", entryResult != null && entryResult.Success ? "ok" : "failed");
                if (entryResult != null && entryResult.Detail.Length > 0)
                {
                    session.Manifest.Set("entry_detail", entryResult.Detail);
                }

                var success = entryResult != null && entryResult.Success;
                _runner.Close(session, success ? "entry-returned" : "entry-failed");
                _log.Info("[staging] game entry returned: " + (success ? "ok" : "failed"));

                return new StagingLaunchResult
                {
                    Status = success ? StagingLaunchStatus.Completed : StagingLaunchStatus.Failed,
                    Message = success ? "session completed" : (entryResult == null ? "entry returned no result" : entryResult.Detail),
                    Run = prepared,
                    Entry = entryResult
                };
            }
            finally
            {
                if (sessionLock != null)
                    sessionLock.Dispose();
            }
        }
    }
}
