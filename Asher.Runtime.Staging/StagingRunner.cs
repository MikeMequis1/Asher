using System;
using System.Collections.Generic;
using System.IO;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Prepares a staging session and stops. There is deliberately no code path here that starts
    /// the game: Phase 2 ends after the session is armed.
    /// </summary>
    public sealed class StagingRunner
    {
        private readonly StagingOptions _options;
        private readonly string _installationPath;
        private readonly string _entryName;
        private readonly IPathInspector _inspector;
        private readonly IDustInstanceProbe _instanceProbe;
        private readonly SessionManager _sessions;
        private readonly IStagingLog _log;
        private readonly Func<Guid> _guidFactory;
        private readonly Func<DateTime> _clock;
        private readonly IWorkingCopyBuilder _workingCopyBuilder;

        public StagingRunner(
            StagingOptions options,
            string installationPath,
            string entryName,
            IPathInspector inspector,
            IDustInstanceProbe instanceProbe,
            IStorageRedirector redirector,
            IWriteGuard writeGuard,
            IStagingLog log,
            Func<Guid> guidFactory = null,
            Func<DateTime> clock = null,
            IWorkingCopyBuilder workingCopyBuilder = null)
        {
            _options = options ?? throw new ArgumentNullException("options");
            _installationPath = installationPath;
            _entryName = entryName;
            _inspector = inspector ?? throw new ArgumentNullException("inspector");
            _instanceProbe = instanceProbe ?? throw new ArgumentNullException("instanceProbe");
            _log = log ?? new NullStagingLog();
            _guidFactory = guidFactory ?? Guid.NewGuid;
            _clock = clock ?? (() => DateTime.UtcNow);
            _workingCopyBuilder = workingCopyBuilder;
            _sessions = new SessionManager(inspector, redirector, writeGuard, log, workingCopyBuilder);
        }

        public StagingRunResult Run()
        {
            if (!_options.Enabled)
            {
                // Normal mode: no filesystem writes, no hooks, no probes.
                return StagingRunResult.Disabled();
            }

            DustInstanceState mutexState;
            try
            {
                mutexState = _instanceProbe.Probe();
            }
            catch (Exception ex)
            {
                return StagingRunResult.Aborted("instance probe failed: " + ex.Message, DustInstanceState.Unknown);
            }

            if (mutexState == DustInstanceState.Present)
            {
                return StagingRunResult.Aborted(
                    "another Dust instance is running (global mutex present); staging aborted",
                    mutexState);
            }
            if (mutexState == DustInstanceState.Unknown)
            {
                return StagingRunResult.Aborted(
                    "cannot determine whether Dust is running (" + (_instanceProbe.Detail ?? "unknown") + "); staging aborted",
                    mutexState);
            }

            StagingLayout layout = null;
            try
            {
                var stagingRoot = StagingPaths.RequireAbsolute(_options.StagingRoot, "staging root");
                StagingPaths.RequirePathLength(stagingRoot, StagingLayout.DefaultMaxPathLength, "staging root");
                StagingPaths.RequireNoReparsePoints(_inspector, stagingRoot, "staging root");

                if (!Directory.Exists(stagingRoot))
                {
                    Directory.CreateDirectory(stagingRoot);
                }

                StagingPaths.RequireNoReparsePoints(_inspector, stagingRoot, "staging root");

                if (_workingCopyBuilder != null)
                {
                    var detected = WorkingCopyBuilder.DetectDistribution(_installationPath);
                    if (detected != GameDistribution.Gog)
                    {
                        return StagingRunResult.Failed(
                            "staging requires a GOG installation; detected " + detected,
                            mutexState);
                    }
                }

                var installationId = BuildInstallationId();
                var sessionId = StagingLayout.NewSessionId(_clock(), _guidFactory());
                layout = StagingLayout.Create(stagingRoot, installationId, sessionId, StagingLayout.DefaultMaxPathLength);

                if (Directory.Exists(layout.Root))
                {
                    return StagingRunResult.Failed("session id already exists: " + layout.Root, mutexState, layout);
                }

                foreach (var orphan in _sessions.RecoverOrphans(stagingRoot))
                {
                    _log.Warn("[staging] marked previous session orphaned: " + orphan);
                }

                layout.CreateDirectories();
                var fileLog = _log as StagingFileLog;
                if (fileLog != null)
                {
                    fileLog.Attach(Path.Combine(layout.LogsPath, "staging.log"));
                }
                var errors = layout.Validate(_inspector);
                if (errors.Count > 0)
                {
                    return StagingRunResult.Failed("layout validation failed: " + string.Join("; ", errors), mutexState, layout);
                }

                StagingSession session;
                // Working directory is process-wide: serialized by the scope and always restored.
                using (CurrentDirectoryScope.Enter(layout.GameCopyPath))
                {
                    session = _sessions.Prepare(
                        layout,
                        _installationPath,
                        _entryName,
                        BuildSeedFiles(),
                        _options.SeedSourceRoot,
                        _workingCopyBuilder == null ? null : BuildWorkingCopyRequest(layout));
                }

                if (session.State != StagingSessionState.Armed)
                {
                    return StagingRunResult.Failed(
                        "session did not reach armed state: " + (session.Manifest["error"] ?? "unknown"),
                        mutexState,
                        layout);
                }

                // Concurrency evidence: recorded, not reserved. The probe never creates/acquires
                // the mutex, so this is a snapshot, not a guarantee.
                session.Manifest.Set("mutex_state", mutexState.ToString().ToLowerInvariant());
                session.Manifest.Set("mutex_limitation",
                    "presence check only; the mutex is not created, acquired or reserved");
                session.Manifest.Save(layout.ManifestPath);

                return StagingRunResult.Prepared(
                    session,
                    mutexState,
                    session.Manifest["hook"] == "installed",
                    session.Manifest["guard"] == "audit-block");
            }
            catch (StagingPathException ex)
            {
                return StagingRunResult.Failed("path policy: " + ex.Message, mutexState, layout);
            }
            catch (Exception ex)
            {
                return StagingRunResult.Failed(ex.GetType().Name + ": " + ex.Message, mutexState, layout);
            }
        }

        public void Close(StagingSession session, string reason = null)
        {
            _sessions.Close(session, reason);
        }

        private WorkingCopyRequest BuildWorkingCopyRequest(StagingLayout layout)
        {
            return new WorkingCopyRequest(
                _installationPath,
                layout.Root,
                layout.GameCopyPath,
                layout.WorkingCopyManifestPath,
                _entryName + ".exe",
                "DustAET.real.exe");
        }

        private string BuildInstallationId()
        {
            if (!string.IsNullOrWhiteSpace(_options.InstallationIdOverride))
            {
                return StagingLayout.SanitizeInstallationId(_options.InstallationIdOverride);
            }

            var name = "installation";
            if (!string.IsNullOrWhiteSpace(_installationPath))
            {
                try
                {
                    var trimmed = _installationPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    var leaf = Path.GetFileName(trimmed);
                    if (!string.IsNullOrWhiteSpace(leaf)) name = leaf;
                }
                catch
                {
                }
            }

            var hash = 0;
            foreach (var ch in (_installationPath ?? string.Empty))
            {
                hash = unchecked(hash * 31 + ch);
            }
            var suffix = ((uint)hash).ToString("x8");
            return StagingLayout.SanitizeInstallationId(name + "-" + suffix);
        }

        private IReadOnlyList<SeedFileSpec> BuildSeedFiles()
        {
            var specs = new List<SeedFileSpec>();
            if (string.IsNullOrWhiteSpace(_options.SeedSourceRoot))
            {
                return specs;
            }

            try
            {
                var sourceRoot = StagingPaths.Normalize(_options.SeedSourceRoot);
                foreach (var slot in _options.SeedSlots ?? new int[0])
                {
                    specs.Add(new SeedFileSpec(
                        StagingPaths.CombineUnder(sourceRoot, "Game Save " + slot + ".sav"),
                        "Game Save " + slot + ".sav"));
                }

                specs.Insert(0, new SeedFileSpec(
                    StagingPaths.CombineUnder(sourceRoot, "Settings.sav"),
                    "Settings.sav"));
            }
            catch (StagingPathException ex)
            {
                _log.Warn("[staging] seed source ignored: " + ex.Message);
            }

            return specs;
        }
    }
}



