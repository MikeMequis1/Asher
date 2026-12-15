using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Owns the staging session lifecycle. Everything here is inert until <see cref="Prepare"/> is
    /// called; the game is never started by this class.
    /// </summary>
    public sealed class SessionManager
    {
        private readonly IPathInspector _inspector;
        private readonly IStorageRedirector _redirector;
        private readonly IWriteGuard _guard;
        private readonly IStagingLog _log;
        private readonly IWorkingCopyBuilder _workingCopyBuilder;
        private readonly ISeedService _seedService;

        public SessionManager(
            IPathInspector inspector,
            IStorageRedirector redirector,
            IWriteGuard guard,
            IStagingLog log,
            IWorkingCopyBuilder workingCopyBuilder = null,
            ISeedService seedService = null)
        {
            _inspector = inspector ?? throw new ArgumentNullException("inspector");
            _redirector = redirector ?? throw new ArgumentNullException("redirector");
            _guard = guard ?? throw new ArgumentNullException("guard");
            _log = log ?? new NullStagingLog();
            _workingCopyBuilder = workingCopyBuilder;
            _seedService = seedService;
        }

        public StagingSession Prepare(
            StagingLayout layout,
            string installationPath,
            string entryName,
            IReadOnlyList<SeedFileSpec> seedFiles,
            string seedSourceRoot,
            WorkingCopyRequest workingCopy = null)
        {
            var manifest = SessionManifest.Create(layout, installationPath, entryName);
            var session = new StagingSession(layout, manifest);

            try
            {
                layout.CreateDirectories();
                var errors = layout.Validate(_inspector);
                if (errors.Count > 0)
                {
                    return Fail(session, "layout validation failed: " + string.Join("; ", errors));
                }

                session.Manifest.Status = StagingSessionState.Preparing;
                Save(session);

                if (_workingCopyBuilder != null && workingCopy != null)
                {
                    var copy = _workingCopyBuilder.Build(workingCopy);
                    session.Manifest.Set("distribution", copy.Distribution.ToString().ToLowerInvariant());
                    session.Manifest.Set("workingcopy", copy.Status);
                    session.Manifest.Set("workingcopy_files", copy.FilesCopied.ToString(CultureInfo.InvariantCulture));
                    session.Manifest.Set("workingcopy_bytes", copy.BytesCopied.ToString(CultureInfo.InvariantCulture));
                    session.Manifest.Set("workingcopy_entry_sha256", copy.EntryHash ?? string.Empty);
                    if (!copy.Success)
                    {
                        return Fail(session, "working copy failed: " + copy.Message);
                    }
                }

                var seeder = _seedService ?? new SeedService(_inspector, _log);
                var seed = seeder.Seed(seedFiles, seedSourceRoot, layout, entryName);
                AppendSeedReport(layout, seed);
                foreach (var entry in seed.Entries)
                {
                    session.Manifest.Set("seed." + entry.FileName, entry.Outcome.ToString().ToLowerInvariant());
                }

                if (!seed.IsUsable)
                {
                    return Fail(session, "seed failed: " + FirstFailure(seed));
                }

                // Re-check physical layout right before any critical operation (TOCTOU is documented,
                // this only reduces the window; it is not an OS sandbox).
                errors = layout.Validate(_inspector);
                if (errors.Count > 0)
                {
                    return Fail(session, "layout changed during preparation: " + string.Join("; ", errors));
                }

                var install = _redirector.Install(layout.SavesPath);
                session.Manifest.Set("hook", install.Success ? "installed" : "failed");
                session.Manifest.Set("hook_detail", install.Detail);
                if (!install.Success)
                {
                    return Fail(session, "hook install failed: " + install.Detail);
                }

                var probe = _redirector.Probe(layout.SavesPath);
                session.Manifest.Set("probe", probe.Success ? "ok" : "failed");
                session.Manifest.Set("probe_path", probe.ResolvedPath);
                if (!probe.Success)
                {
                    _redirector.Uninstall();
                    return Fail(session, "probe failed: " + probe.Detail);
                }

                var allowRoots = new[]
                {
                    // The whole session tree: manifest and seed live here, everything else is the
                    // game's own working area. Writes outside the session remain blocked.
                    layout.Root,
                    layout.SavesPath,
                    layout.GameCopyPath,
                    layout.LogsPath,
                    layout.TemporaryPath
                };
                var guard = _guard.Install(allowRoots, layout.WriteGuardLogPath);
                session.Manifest.Set("guard", guard.Success ? "audit-block" : "failed");
                session.Manifest.Set("guard_detail", guard.Detail);
                if (!guard.Success)
                {
                    _redirector.Uninstall();
                    return Fail(session, "write guard install failed: " + guard.Detail);
                }

                errors = layout.Validate(_inspector);
                if (errors.Count > 0)
                {
                    _guard.Uninstall();
                    _redirector.Uninstall();
                    return Fail(session, "layout changed before arming: " + string.Join("; ", errors));
                }

                session.Manifest.Status = StagingSessionState.Armed;
                session.Manifest.Set("armed_utc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                Save(session);
                _log.Info("[staging] session armed: " + layout.SessionId);
                return session;
            }
            catch (Exception ex)
            {
                try
                {
                    _guard.Uninstall();
                }
                catch
                {
                }
                try
                {
                    _redirector.Uninstall();
                }
                catch
                {
                }
                return Fail(session, ex.GetType().Name + ": " + ex.Message);
            }
        }

        /// <summary>Normal close: remove hooks, persist Closed. Never deletes files.</summary>
        public void Close(StagingSession session, string reason = null)
        {
            if (session == null) return;
            try
            {
                _guard.Uninstall();
            }
            catch (Exception ex)
            {
                _log.Warn("[staging] guard uninstall failed: " + ex.Message);
            }
            try
            {
                _redirector.Uninstall();
            }
            catch (Exception ex)
            {
                _log.Warn("[staging] hook uninstall failed: " + ex.Message);
            }

            session.Manifest.Set("guard", "removed");
            session.Manifest.Set("hook", "removed");
            session.Manifest.Status = StagingSessionState.Closed;
            if (!string.IsNullOrEmpty(reason)) session.Manifest.Set("close_reason", reason);
            session.Manifest.Set("closed_utc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            Save(session);
            _log.Info("[staging] session closed: " + session.Layout.SessionId);
        }

        /// <summary>
        /// Recognises sessions left Armed by an abrupt exit. Files are preserved; nothing is deleted.
        /// </summary>
        public IReadOnlyList<string> RecoverOrphans(string stagingRoot)
        {
            var recovered = new List<string>();
            if (string.IsNullOrWhiteSpace(stagingRoot) || !Directory.Exists(stagingRoot))
            {
                return recovered;
            }

            foreach (var installation in Directory.GetDirectories(stagingRoot))
            {
                foreach (var session in Directory.GetDirectories(installation))
                {
                    var manifestPath = Path.Combine(session, SessionManifest.FileName);
                    if (!File.Exists(manifestPath)) continue;

                    try
                    {
                        var manifest = SessionManifest.Load(manifestPath);
                        if (manifest.Status != StagingSessionState.Armed
                            && manifest.Status != StagingSessionState.Preparing)
                            continue;
                        manifest.Set("previous_status", StagingSessionStates.Format(manifest.Status));
                        manifest.Status = StagingSessionState.Orphaned;
                        manifest.Set("orphaned_utc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                        manifest.Save(manifestPath);
                        recovered.Add(session);
                        _log.Warn("[staging] orphaned session preserved: " + session);
                    }
                    catch (Exception ex)
                    {
                        _log.Warn("[staging] orphan scan failed for " + session + ": " + ex.Message);
                    }
                }
            }

            return recovered;
        }

        private StagingSession Fail(StagingSession session, string error)
        {
            session.Manifest.Status = StagingSessionState.Failed;
            session.Manifest.Set("error", error);
            session.Manifest.Set("failed_utc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            Save(session);
            _log.Error("[staging] preparation failed: " + error);
            return session;
        }

        private void Save(StagingSession session)
        {
            session.Manifest.Save(session.Layout.ManifestPath);
        }

        private static void AppendSeedReport(StagingLayout layout, SeedReport report)
        {
            try
            {
                File.AppendAllText(layout.SeedReportPath, report.ToLog());
            }
            catch
            {
            }
        }

        private static string FirstFailure(SeedReport report)
        {
            foreach (var entry in report.Entries)
            {
                if (entry.Outcome == SeedOutcome.HashMismatch
                    || entry.Outcome == SeedOutcome.Unauthorized
                    || entry.Outcome == SeedOutcome.Failed)
                {
                    return entry.FileName + "=" + entry.Outcome + (entry.Detail.Length > 0 ? " (" + entry.Detail + ")" : string.Empty);
                }
            }
            return "unknown";
        }
    }

    internal sealed class NullStagingLog : IStagingLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message) { }
    }
}


