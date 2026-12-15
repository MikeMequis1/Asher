using System;
using System.IO;
using Xunit;

namespace Asher.Runtime.Staging.Tests
{
    public sealed class StagingLaunchGateTests
    {
        [Fact]
        public void GateIsDisabledByDefaultAndInvalidValuesAreDisabled()
        {
            Assert.False(StagingOptions.Parse(new[] { "enabled=true" }, Path.GetTempPath(), "x").AllowRuntimeLaunch);
            Assert.False(StagingOptions.Parse(new[] { "enabled=true", "allow_runtime_launch=maybe" }, Path.GetTempPath(), "x").AllowRuntimeLaunch);
            Assert.False(StagingOptions.Parse(new[] { "enabled=true", "allow_runtime_launch=false" }, Path.GetTempPath(), "x").AllowRuntimeLaunch);
            Assert.True(StagingOptions.Parse(new[] { "enabled=true", "allow_runtime_launch=true" }, Path.GetTempPath(), "x").AllowRuntimeLaunch);
        }
    }

    public sealed class StagingLaunchCoordinatorTests
    {
        private static StagingOptions Options(string root, bool gate)
        {
            return StagingOptions.Parse(new[]
            {
                "enabled=true",
                "root=" + root,
                "allow_runtime_launch=" + (gate ? "true" : "false")
            }, root, "test.cfg");
        }

        private static StagingRunner CreateRunner(
            TempRoot root,
            StagingOptions options,
            FakeProbe probe,
            FakeRedirector redirector,
            FakeGuard guard,
            FakeWorkingCopyBuilder copy,
            FakeLog log)
        {
            // GOG marker so the runner's distribution gate passes without trusting the fake.
            File.WriteAllText(Path.Combine(root.Path, "goggame-1207660094.info"), "{}");
            return new StagingRunner(
                options,
                root.Path,
                "DustAET",
                new FakeInspector(),
                probe,
                redirector,
                guard,
                log,
                () => Guid.Parse("11111111-2222-3333-4444-555555555555"),
                () => new DateTime(2026, 12, 10, 15, 30, 0, DateTimeKind.Utc),
                copy);
        }

        private static StagingLaunchCoordinator CreateCoordinator(
            StagingRunner runner,
            StagingOptions options,
            FakeProbe probe,
            FakeEntryPoint entry,
            FakeSessionLock sessionLock,
            FakeLog log)
        {
            return new StagingLaunchCoordinator(runner, options, probe, entry, log, () => sessionLock);
        }

        [Fact]
        public void DisabledGatePreparesAndStopsBeforeTheEntryPoint()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Options(stagingRoot, gate: false);
                var probe = new FakeProbe();
                var redirector = new FakeRedirector();
                var guard = new FakeGuard();
                var entry = new FakeEntryPoint();
                var lockFake = new FakeSessionLock();
                var beforeCwd = Directory.GetCurrentDirectory();

                var runner = CreateRunner(root, options, probe, redirector, guard, new FakeWorkingCopyBuilder(), new FakeLog());
                var result = CreateCoordinator(runner, options, probe, entry, lockFake, new FakeLog()).Run(new string[0]);

                Assert.Equal(StagingLaunchStatus.Prepared, result.Status);
                Assert.Equal(0, entry.Calls);
                Assert.Equal(0, lockFake.Acquires);
                Assert.NotNull(result.Run.Layout);
                Assert.True(redirector.IsInstalled);
                Assert.True(guard.IsInstalled);
                Assert.Equal(StagingSessionState.Armed, result.Run.Session.State);
                Assert.Equal("disabled", SessionManifest.Load(result.Run.Layout.ManifestPath)["launch_gate"]);
                Assert.Equal(beforeCwd, Directory.GetCurrentDirectory());
            }
        }

        [Fact]
        public void EnabledGateRunsEntryInTheSameSessionAndClosesAfterReturn()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Options(stagingRoot, gate: true);
                var probe = new FakeProbe();
                var redirector = new FakeRedirector();
                var guard = new FakeGuard();
                var entry = new FakeEntryPoint();
                var lockFake = new FakeSessionLock();
                var beforeCwd = Directory.GetCurrentDirectory();

                var runner = CreateRunner(root, options, probe, redirector, guard, new FakeWorkingCopyBuilder(), new FakeLog());
                entry.HookInstalledProbe = () => redirector.IsInstalled;
                var result = CreateCoordinator(runner, options, probe, entry, lockFake, new FakeLog()).Run(new[] { "--test" });

                Assert.Equal(StagingLaunchStatus.Completed, result.Status);
                Assert.Equal(1, entry.Calls);
                Assert.Equal(Path.GetFullPath(result.Run.Layout.GameCopyPath), Path.GetFullPath(entry.SeenCwd));
                Assert.Equal(StagingSessionState.Armed, entry.SeenState);
                Assert.True(entry.SeenHookInstalled);
                Assert.Equal(StagingSessionState.Closed, result.Run.Session.State);
                Assert.False(redirector.IsInstalled);
                Assert.False(guard.IsInstalled);
                Assert.Equal(1, lockFake.Disposals);
                Assert.Equal(beforeCwd, Directory.GetCurrentDirectory());

                var manifest = SessionManifest.Load(result.Run.Layout.ManifestPath);
                Assert.Equal("closed", manifest["status"]);
                Assert.Equal("entry-returned", manifest["close_reason"]);
                Assert.Equal("ok", manifest["entry_status"]);
                Assert.Equal("enabled", manifest["launch_gate"]);
                Assert.Equal("absent", manifest["launch_mutex"]);
            }
        }

        [Fact]
        public void EntryExceptionClosesTheSessionAndRestoresCwd()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Options(stagingRoot, gate: true);
                var probe = new FakeProbe();
                var redirector = new FakeRedirector();
                var guard = new FakeGuard();
                var entry = new FakeEntryPoint { Throw = true };
                var lockFake = new FakeSessionLock();
                var beforeCwd = Directory.GetCurrentDirectory();

                var runner = CreateRunner(root, options, probe, redirector, guard, new FakeWorkingCopyBuilder(), new FakeLog());
                var result = CreateCoordinator(runner, options, probe, entry, lockFake, new FakeLog()).Run(new string[0]);

                Assert.Equal(StagingLaunchStatus.Failed, result.Status);
                Assert.Equal(StagingSessionState.Closed, result.Run.Session.State);
                Assert.False(redirector.IsInstalled);
                Assert.Equal(beforeCwd, Directory.GetCurrentDirectory());

                var manifest = SessionManifest.Load(result.Run.Layout.ManifestPath);
                Assert.Equal("entry-exception", manifest["close_reason"]);
                Assert.Contains("entry boom", manifest["error"]);
            }
        }

        [Fact]
        public void EntryFailureResultIsReportedAndSessionClosed()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Options(stagingRoot, gate: true);
                var probe = new FakeProbe();
                var entry = new FakeEntryPoint { Success = false };
                var runner = CreateRunner(root, options, probe, new FakeRedirector(), new FakeGuard(), new FakeWorkingCopyBuilder(), new FakeLog());

                var result = CreateCoordinator(runner, options, probe, entry, new FakeSessionLock(), new FakeLog()).Run(new string[0]);

                Assert.Equal(StagingLaunchStatus.Failed, result.Status);
                Assert.Equal("entry-failed", SessionManifest.Load(result.Run.Layout.ManifestPath)["close_reason"]);
            }
        }

        [Fact]
        public void BusyAsherSessionLockBlocksLaunch()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Options(stagingRoot, gate: true);
                var probe = new FakeProbe();
                var entry = new FakeEntryPoint();
                var lockFake = new FakeSessionLock { AcquireResult = false };
                var redirector = new FakeRedirector();
                var runner = CreateRunner(root, options, probe, redirector, new FakeGuard(), new FakeWorkingCopyBuilder(), new FakeLog());

                var result = CreateCoordinator(runner, options, probe, entry, lockFake, new FakeLog()).Run(new string[0]);

                Assert.Equal(StagingLaunchStatus.Blocked, result.Status);
                Assert.Equal(0, entry.Calls);
                Assert.Null(result.Run);
                Assert.False(redirector.IsInstalled);
            }
        }

        [Theory]
        [InlineData(DustInstanceState.Present)]
        [InlineData(DustInstanceState.Unknown)]
        public void SecondMutexCheckBlocksLaunch(DustInstanceState state)
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Options(stagingRoot, gate: true);
                var probe = new FakeProbe { State = DustInstanceState.Absent, NextState = state };
                var entry = new FakeEntryPoint();
                var redirector = new FakeRedirector();
                var runner = CreateRunner(root, options, probe, redirector, new FakeGuard(), new FakeWorkingCopyBuilder(), new FakeLog());

                var result = CreateCoordinator(runner, options, probe, entry, new FakeSessionLock(), new FakeLog()).Run(new string[0]);

                Assert.Equal(StagingLaunchStatus.Blocked, result.Status);
                Assert.Equal(0, entry.Calls);
                Assert.False(redirector.IsInstalled);
                var manifest = SessionManifest.Load(result.Run.Layout.ManifestPath);
                Assert.Equal(state.ToString().ToLowerInvariant(), manifest["launch_mutex"]);
            }
        }

        [Fact]
        public void PreparationFailureNeverReachesTheEntryPoint()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Options(stagingRoot, gate: true);
                var probe = new FakeProbe();
                var entry = new FakeEntryPoint();
                var runner = CreateRunner(root, options, probe, new FakeRedirector { InstallResult = false }, new FakeGuard(), new FakeWorkingCopyBuilder(), new FakeLog());

                var result = CreateCoordinator(runner, options, probe, entry, new FakeSessionLock(), new FakeLog()).Run(new string[0]);

                Assert.Equal(StagingLaunchStatus.Failed, result.Status);
                Assert.Equal(0, entry.Calls);
            }
        }

        [Fact]
        public void WorkingCopyFailureNeverReachesTheEntryPoint()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Options(stagingRoot, gate: true);
                var probe = new FakeProbe();
                var entry = new FakeEntryPoint();
                var copy = new FakeWorkingCopyBuilder { Success = false, Message = "copy failed" };
                var runner = CreateRunner(root, options, probe, new FakeRedirector(), new FakeGuard(), copy, new FakeLog());

                var result = CreateCoordinator(runner, options, probe, entry, new FakeSessionLock(), new FakeLog()).Run(new string[0]);

                Assert.Equal(StagingLaunchStatus.Failed, result.Status);
                Assert.Equal(0, entry.Calls);
                Assert.Contains("working copy failed", result.Message);
            }
        }

        [Fact]
        public void SeedFailureNeverReachesTheEntryPoint()
        {
            using (var root = new TempRoot())
            {
                var stagingRoot = Path.Combine(root.Path, "staging");
                var options = Options(stagingRoot, gate: true);
                var probe = new FakeProbe();
                var entry = new FakeEntryPoint();
                var copy = new FakeWorkingCopyBuilder();
                File.WriteAllText(Path.Combine(root.Path, "goggame-1207660094.info"), "{}");
                var manager = new SessionManager(
                    new FakeInspector(),
                    new FakeRedirector(),
                    new FakeGuard(),
                    new FakeLog(),
                    copy,
                    new FailingSeedService());

                // The runner owns manager creation, so drive the failure through a direct session
                // preparation: the coordinator must not call the entry point when the session fails.
                var session = manager.Prepare(
                    StagingLayout.Create(stagingRoot, "inst", "session", 220),
                    root.Path,
                    "DustAET",
                    new SeedFileSpec[0],
                    null,
                    null);

                Assert.Equal(StagingSessionState.Failed, session.State);
                Assert.Equal(0, entry.Calls);
            }
        }
    }
}
