using System;
using System.Collections.Generic;
using System.IO;
using Asher.Runtime.Staging;

namespace Asher.Runtime.Staging.Tests
{
    internal sealed class TempRoot : IDisposable
    {
        public TempRoot()
        {
            Path = System.IO.Path.Combine(
                System.IO.Path.GetTempPath(),
                "asher-staging-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        public string Path { get; private set; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path)) Directory.Delete(Path, true);
            }
            catch
            {
            }
        }
    }

    internal sealed class FakeLog : IStagingLog
    {
        public readonly List<string> Messages = new List<string>();

        public void Info(string message) { Messages.Add("INFO " + message); }
        public void Warn(string message) { Messages.Add("WARN " + message); }
        public void Error(string message) { Messages.Add("ERROR " + message); }
    }

    internal sealed class FakeInspector : IPathInspector
    {
        public readonly HashSet<string> Reparse = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool Exists(string path)
        {
            return File.Exists(path) || Directory.Exists(path);
        }

        public bool IsReparsePoint(string path)
        {
            return Reparse.Contains(Normalize(path));
        }

        public string FindReparsePoint(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            var full = Normalize(path);
            foreach (var candidate in Reparse)
            {
                if (string.Equals(candidate, full, StringComparison.OrdinalIgnoreCase)) return candidate;
                if (full.StartsWith(candidate + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    return candidate;
                }
            }
            return null;
        }

        private static string Normalize(string path)
        {
            return System.IO.Path.GetFullPath(path)
                .TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        }
    }

    internal sealed class FakeProbe : IDustInstanceProbe
    {
        public DustInstanceState State = DustInstanceState.Absent;
        public DustInstanceState? NextState;
        public int Calls;
        public string Detail { get; private set; }

        public DustInstanceState Probe()
        {
            Calls++;
            if (NextState.HasValue && Calls > 1)
            {
                Detail = "fake:" + NextState.Value;
                return NextState.Value;
            }
            Detail = "fake:" + State;
            return State;
        }
    }

    internal sealed class FakeWorkingCopyBuilder : IWorkingCopyBuilder
    {
        public bool Success = true;
        public string Message = "ok";
        public int Calls;
        public WorkingCopyRequest LastRequest;

        public WorkingCopyResult Build(WorkingCopyRequest request)
        {
            Calls++;
            LastRequest = request;
            for (var i = 0; i < 1; i++)
            {
                // keep the fake side-effect free
            }
            return new WorkingCopyResult
            {
                Success = Success,
                Status = Success ? "complete" : "failed",
                Message = Message,
                Distribution = GameDistribution.Gog,
                FilesCopied = Success ? 1 : 0,
                EntryHash = "hash",
                RealExeHash = "hash"
            };
        }
    }

    internal sealed class FakeEntryPoint : IGameEntryPoint
    {
        public bool Success = true;
        public bool Throw;
        public int Calls;
        public string SeenCwd;
        public StagingSessionState SeenState;
        public bool SeenHookInstalled;
        public string SeenWorkingCopy;
        public Func<bool> HookInstalledProbe;

        public string Name { get { return "fake-entry"; } }

        public GameEntryResult Run(StagingLaunchContext context)
        {
            Calls++;
            SeenCwd = System.IO.Directory.GetCurrentDirectory();
            SeenWorkingCopy = context.WorkingCopyPath;
            SeenState = context.Session.State;
            SeenHookInstalled = HookInstalledProbe != null && HookInstalledProbe();
            if (Throw) throw new InvalidOperationException("entry boom");
            return Success ? GameEntryResult.Ok("ok") : GameEntryResult.Fail("entry failed");
        }
    }

    internal sealed class FakeSessionLock : IStagingSessionLock
    {
        public bool AcquireResult = true;
        public int Acquires;
        public int Disposals;
        public string Name { get { return "fake-lock"; } }

        public bool TryAcquire(out string detail)
        {
            Acquires++;
            detail = AcquireResult ? string.Empty : "fake lock busy";
            return AcquireResult;
        }

        public void Dispose()
        {
            Disposals++;
        }
    }

    internal sealed class FailingSeedService : ISeedService
    {
        public SeedReport Seed(
            IReadOnlyList<SeedFileSpec> files,
            string authorizedSourceRoot,
            StagingLayout layout,
            string entryName)
        {
            return new SeedReport(new[]
            {
                new SeedEntry("Settings.sav", string.Empty, string.Empty, SeedOutcome.HashMismatch, "forced")
            });
        }
    }

    internal sealed class FakeRedirector : IStorageRedirector
    {
        public bool InstallResult = true;
        public bool ProbeResult = true;
        public string ProbePath;
        public bool ThrowOnProbe;
        public int InstallCalls;
        public int ProbeCalls;
        public int UninstallCalls;
        public bool IsInstalled { get; private set; }

        public StagingOperationResult Install(string stagingSavesRoot)
        {
            InstallCalls++;
            IsInstalled = InstallResult;
            return InstallResult ? StagingOperationResult.Ok("installed") : StagingOperationResult.Fail("forced install failure");
        }

        public StorageProbeResult Probe(string stagingSavesRoot)
        {
            ProbeCalls++;
            if (ThrowOnProbe) throw new InvalidOperationException("forced probe exception");
            var path = ProbePath ?? System.IO.Path.Combine(stagingSavesRoot, "SavedGames", "Entry", "AsherStagingProbe", "Player1");
            return ProbeResult
                ? new StorageProbeResult(true, path, "ok")
                : new StorageProbeResult(false, path, "forced probe failure");
        }

        public void Uninstall()
        {
            UninstallCalls++;
            IsInstalled = false;
        }
    }

    internal sealed class FakeGuard : IWriteGuard
    {
        public bool InstallResult = true;
        public int InstallCalls;
        public int UninstallCalls;
        public IReadOnlyList<string> AllowRoots;
        public string LogPath;
        public bool IsInstalled { get; private set; }
        public WriteGuardMode Mode { get { return WriteGuardMode.AuditAndBlock; } }

        public StagingOperationResult Install(IReadOnlyList<string> allowRoots, string logPath)
        {
            InstallCalls++;
            AllowRoots = allowRoots;
            LogPath = logPath;
            IsInstalled = InstallResult;
            return InstallResult ? StagingOperationResult.Ok("audit-block") : StagingOperationResult.Fail("forced guard failure");
        }

        public void Uninstall()
        {
            UninstallCalls++;
            IsInstalled = false;
        }
    }
}
