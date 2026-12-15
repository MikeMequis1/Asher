using System;
using System.Collections.Generic;
using System.IO;
using Asher.Runtime.Staging;
using Xunit;

namespace Asher.Runtime.Staging.Tests
{
    public sealed class StagingRunnerTests
    {
        private static StagingOptions Enabled(string root)
        {
            return StagingOptions.Parse(new[] { "enabled=true", "root=" + root }, root, "test.cfg");
        }

        private static StagingRunner CreateRunner(
            StagingOptions options,
            TempRoot root,
            FakeProbe probe,
            FakeRedirector redirector,
            FakeGuard guard,
            FakeInspector inspector,
            FakeLog log,
            Guid? guid = null,
            DateTime? clock = null)
        {
            var fixedGuid = guid ?? Guid.Parse("11111111-2222-3333-4444-555555555555");
            var fixedClock = clock ?? new DateTime(2026, 12, 10, 15, 30, 0, DateTimeKind.Utc);
            return new StagingRunner(
                options,
                root.Path,
                "DustAET",
                inspector,
                probe,
                redirector,
                guard,
                log,
                () => fixedGuid,
                () => fixedClock);
        }

        private static string CreateSeedSource(TempRoot root, bool withSlot)
        {
            var source = Path.Combine(root.Path, "real-saves-synthetic");
            Directory.CreateDirectory(source);
            File.WriteAllBytes(Path.Combine(source, "Settings.sav"), new byte[] { 1, 2, 3, 4, 5 });
            if (withSlot)
            {
                File.WriteAllBytes(Path.Combine(source, "Game Save 0.sav"), new byte[] { 9, 9, 9, 9, 9, 9 });
            }
            return source;
        }

        [Fact]
        public void Disabled_mode_touches_nothing()
        {
            using (var root = new TempRoot())
            {
                var probe = new FakeProbe();
                var redirector = new FakeRedirector();
                var guard = new FakeGuard();
                var runner = CreateRunner(StagingOptions.Disabled(), root, probe, redirector, guard, new FakeInspector(), new FakeLog());

                var result = runner.Run();

                Assert.Equal(StagingRunStatus.Disabled, result.Status);
                Assert.Equal(0, probe.Calls);
                Assert.Equal(0, redirector.InstallCalls);
                Assert.Equal(0, guard.InstallCalls);
                Assert.Empty(Directory.GetDirectories(root.Path));
            }
        }

        [Fact]
        public void Enabled_mode_prepares_session_and_never_starts_the_game()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var seedSource = CreateSeedSource(root, true);
                var options = StagingOptions.Parse(new[]
                {
                    "enabled=true",
                    "root=" + stagingRoot,
                    "seed_source=" + seedSource,
                    "seed_slots=0"
                }, stagingRoot, "test.cfg");

                var probe = new FakeProbe();
                var redirector = new FakeRedirector();
                var guard = new FakeGuard();
                var log = new FakeLog();
                var beforeCwd = Directory.GetCurrentDirectory();

                var result = CreateRunner(options, root, probe, redirector, guard, new FakeInspector(), log).Run();

                Assert.Equal(StagingRunStatus.Prepared, result.Status);
                Assert.Equal(DustInstanceState.Absent, result.MutexState);
                Assert.NotNull(result.Session);
                Assert.Equal(StagingSessionState.Armed, result.Session.State);
                Assert.True(result.HookInstalled);
                Assert.True(result.GuardInstalled);
                Assert.False(result.GameStarted);
                Assert.Equal(beforeCwd, Directory.GetCurrentDirectory());

                Assert.True(Directory.Exists(result.Layout.GameCopyPath));
                Assert.True(Directory.Exists(result.Layout.SavesPath));
                Assert.True(File.Exists(result.Layout.ManifestPath));

                var manifest = SessionManifest.Load(result.Layout.ManifestPath);
                Assert.Equal(StagingSessionState.Armed, manifest.Status);
                Assert.Equal("installed", manifest["hook"]);
                Assert.Equal("audit-block", manifest["guard"]);
                Assert.Equal("ok", manifest["probe"]);
                Assert.Equal("copied", manifest["seed.Settings.sav"]);
                Assert.Equal("copied", manifest["seed.Game Save 0.sav"]);

                var container = result.Layout.GetContainerRoot("DustAET");
                Assert.True(File.Exists(Path.Combine(container, "Settings.sav")));
                Assert.True(File.Exists(Path.Combine(container, "Game Save 0.sav")));
            }
        }

        [Fact]
        public void Duplicate_session_id_is_rejected()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Enabled(stagingRoot);
                var runner = CreateRunner(options, root, new FakeProbe(), new FakeRedirector(), new FakeGuard(), new FakeInspector(), new FakeLog());

                Assert.Equal(StagingRunStatus.Prepared, runner.Run().Status);
                var second = runner.Run();
                Assert.Equal(StagingRunStatus.Failed, second.Status);
                Assert.Contains("already exists", second.Message);
            }
        }

        [Fact]
        public void Relative_staging_root_is_rejected()
        {
            using (var root = new TempRoot())
            {
                var options = StagingOptions.Parse(new[] { "enabled=true", "root=relative\\staging" }, root.Path, "test.cfg");
                var result = CreateRunner(options, root, new FakeProbe(), new FakeRedirector(), new FakeGuard(), new FakeInspector(), new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Failed, result.Status);
                Assert.Contains("absolute", result.Message, StringComparison.OrdinalIgnoreCase);
            }
        }

        [Fact]
        public void Present_mutex_aborts_without_creating_a_session()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var probe = new FakeProbe { State = DustInstanceState.Present };
                var result = CreateRunner(Enabled(stagingRoot), root, probe, new FakeRedirector(), new FakeGuard(), new FakeInspector(), new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Aborted, result.Status);
                Assert.False(Directory.Exists(stagingRoot));
            }
        }

        [Fact]
        public void Unknown_mutex_aborts()
        {
            using (var root = new TempRoot())
            {
                var probe = new FakeProbe { State = DustInstanceState.Unknown };
                var result = CreateRunner(Enabled(Path.Combine(root.Path, "staging")), root, probe, new FakeRedirector(), new FakeGuard(), new FakeInspector(), new FakeLog()).Run();
                Assert.Equal(StagingRunStatus.Aborted, result.Status);
            }
        }

        [Fact]
        public void Hook_install_failure_never_arms_the_session()
        {
            using (var root = new TempRoot())
            {
                var redirector = new FakeRedirector { InstallResult = false };
                var guard = new FakeGuard();
                var result = CreateRunner(Enabled(Path.Combine(root.Path, "staging")), root, new FakeProbe(), redirector, guard, new FakeInspector(), new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Failed, result.Status);
                Assert.Equal(0, guard.InstallCalls);
                var manifest = SessionManifest.Load(result.Layout.ManifestPath);
                Assert.Equal(StagingSessionState.Failed, manifest.Status);
                Assert.Contains("hook install failed", manifest["error"]);
            }
        }

        [Fact]
        public void Probe_result_outside_staging_is_rejected()
        {
            using (var root = new TempRoot())
            {
                var redirector = new FakeRedirector
                {
                    ProbeResult = false,
                    ProbePath = Path.Combine(root.Path, "outside-staging")
                };
                var result = CreateRunner(Enabled(Path.Combine(root.Path, "staging")), root, new FakeProbe(), redirector, new FakeGuard(), new FakeInspector(), new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Failed, result.Status);
                Assert.Contains("probe", SessionManifest.Load(result.Layout.ManifestPath)["error"]);
            }
        }

        [Fact]
        public void Probe_failure_uninstalls_the_hook()
        {
            using (var root = new TempRoot())
            {
                var redirector = new FakeRedirector { ProbeResult = false };
                var result = CreateRunner(Enabled(Path.Combine(root.Path, "staging")), root, new FakeProbe(), redirector, new FakeGuard(), new FakeInspector(), new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Failed, result.Status);
                Assert.Equal(1, redirector.UninstallCalls);
                Assert.Equal(StagingSessionState.Failed, SessionManifest.Load(result.Layout.ManifestPath).Status);
            }
        }

        [Fact]
        public void Probe_exception_is_contained()
        {
            using (var root = new TempRoot())
            {
                var redirector = new FakeRedirector { ThrowOnProbe = true };
                var result = CreateRunner(Enabled(Path.Combine(root.Path, "staging")), root, new FakeProbe(), redirector, new FakeGuard(), new FakeInspector(), new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Failed, result.Status);
                Assert.Equal(1, redirector.UninstallCalls);
            }
        }

        [Fact]
        public void Guard_failure_uninstalls_the_hook()
        {
            using (var root = new TempRoot())
            {
                var redirector = new FakeRedirector();
                var guard = new FakeGuard { InstallResult = false };
                var result = CreateRunner(Enabled(Path.Combine(root.Path, "staging")), root, new FakeProbe(), redirector, guard, new FakeInspector(), new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Failed, result.Status);
                Assert.Equal(1, redirector.UninstallCalls);
            }
        }

        [Fact]
        public void Reparse_point_root_is_rejected_before_any_session()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                Directory.CreateDirectory(stagingRoot);
                var inspector = new FakeInspector();
                inspector.Reparse.Add(Path.GetFullPath(stagingRoot));

                var result = CreateRunner(Enabled(stagingRoot), root, new FakeProbe(), new FakeRedirector(), new FakeGuard(), inspector, new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Failed, result.Status);
                Assert.Contains("reparse", result.Message, StringComparison.OrdinalIgnoreCase);
                Assert.Empty(Directory.GetDirectories(stagingRoot));
            }
        }

        [Fact]
        public void Armed_session_from_a_previous_run_is_marked_orphaned()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var previous = Path.Combine(stagingRoot, "installation", "20261209-120000-deadbeef");
                Directory.CreateDirectory(previous);
                var manifest = new SessionManifest();
                manifest.Status = StagingSessionState.Armed;
                manifest.Set("session", "20261209-120000-deadbeef");
                manifest.Save(Path.Combine(previous, SessionManifest.FileName));
                File.WriteAllText(Path.Combine(previous, "Settings.sav"), "preserve-me");

                var result = CreateRunner(Enabled(stagingRoot), root, new FakeProbe(), new FakeRedirector(), new FakeGuard(), new FakeInspector(), new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Prepared, result.Status);
                var reloaded = SessionManifest.Load(Path.Combine(previous, SessionManifest.FileName));
                Assert.Equal(StagingSessionState.Orphaned, reloaded.Status);
                Assert.True(File.Exists(Path.Combine(previous, "Settings.sav")));
            }
        }

        [Fact]
        public void Preparing_session_from_a_previous_crash_is_marked_orphaned()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var previous = Path.Combine(stagingRoot, "installation", "20261209-120001-feedface");
                Directory.CreateDirectory(previous);
                var manifest = new SessionManifest();
                manifest.Status = StagingSessionState.Preparing;
                manifest.Set("session", "20261209-120001-feedface");
                manifest.Save(Path.Combine(previous, SessionManifest.FileName));
                File.WriteAllText(Path.Combine(previous, "Settings.sav"), "preserve-me");

                var result = CreateRunner(Enabled(stagingRoot), root, new FakeProbe(), new FakeRedirector(), new FakeGuard(), new FakeInspector(), new FakeLog()).Run();

                Assert.Equal(StagingRunStatus.Prepared, result.Status);
                var reloaded = SessionManifest.Load(Path.Combine(previous, SessionManifest.FileName));
                Assert.Equal(StagingSessionState.Orphaned, reloaded.Status);
                Assert.Equal("preparing", reloaded["previous_status"]);
                Assert.True(File.Exists(Path.Combine(previous, "Settings.sav")));
            }
        }

        [Fact]
        public void Close_removes_hooks_and_marks_closed()
        {
            using (var root = new TempRoot())
            {
                var redirector = new FakeRedirector();
                var guard = new FakeGuard();
                var stagingRoot = Path.Combine(root.Path, "staging");
                var result = CreateRunner(Enabled(stagingRoot), root, new FakeProbe(), redirector, guard, new FakeInspector(), new FakeLog()).Run();
                Assert.Equal(StagingRunStatus.Prepared, result.Status);

                var manager = new SessionManager(new FakeInspector(), redirector, guard, new FakeLog());
                manager.Close(result.Session);

                Assert.Equal(StagingSessionState.Closed, result.Session.State);
                Assert.True(redirector.UninstallCalls >= 1);
                Assert.True(guard.UninstallCalls >= 1);
                Assert.Equal(StagingSessionState.Closed, SessionManifest.Load(result.Layout.ManifestPath).Status);
            }
        }
    }
}
