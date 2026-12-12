using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Runtime.Staging;
using Asher.Services.Interfaces;
using Asher.Services.Staging;

namespace Asher.Services.Tests;

public sealed class StagingRebuildTests
{
    private static string CreateGogInstall(string root)
    {
        var install = Path.Combine(root, "gog-dust");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "DustAET.exe"), "launcher");
        File.WriteAllBytes(Path.Combine(install, "DustAET.real.exe"), new byte[] { 0x4D, 0x5A, 1, 2, 3 });
        File.WriteAllText(Path.Combine(install, "PartsWrapped.dll"), "wrapper");
        File.WriteAllText(Path.Combine(install, "goggame-1207660094.info"), "{}");
        Directory.CreateDirectory(Path.Combine(install, "Asher"));
        File.WriteAllText(Path.Combine(install, "Asher", "Asher.Runtime.dll"), "runtime");
        File.WriteAllText(Path.Combine(install, "Asher", "Asher.SDK.dll"), "sdk");
        File.WriteAllText(Path.Combine(install, "Asher", "0Harmony.dll"), "harmony");
        Directory.CreateDirectory(Path.Combine(install, "data", "dialogue"));
        File.WriteAllText(Path.Combine(install, "data", "dialogue", "prologue.dsc"), "dialogue");
        Directory.CreateDirectory(Path.Combine(install, "content", "gfx"));
        File.WriteAllText(Path.Combine(install, "content", "gfx", "main.xnb"), "xnb");
        return install;
    }

    private static (StagingService Service, InMemorySettings Settings) CreateService(
        string install,
        IWorkingCopyBuilder? builder = null,
        Func<bool>? sessionActive = null)
    {
        var settings = new InMemorySettings();
        settings.Current.Installations.Add(new GameInstallation
        {
            Id = "install-1",
            Path = install,
            DisplayName = "Dust",
            Distribution = "GOG",
            AsherState = "installed"
        });
        settings.Current.ActiveInstallationId = "install-1";
        return (new StagingService(settings, PlatformInfo.Current, builder, sessionActive), settings);
    }

    [Fact]
    public void Rebuild_creates_a_new_active_profile_and_preserves_the_old_one()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging");
        var (service, settings) = CreateService(install);
        var beforeSource = Snapshot(install);

        var first = service.Create("install-1", root);
        Directory.CreateDirectory(first.SavesPath);
        File.WriteAllText(Path.Combine(first.SavesPath, "keep.sav"), "old-saves");
        var oldWorkingCopy = first.WorkingCopyPath;

        var rebuilt = service.Rebuild(first.Id);

        Assert.Equal(StagingService.StatusReady, rebuilt.Status);
        Assert.NotEqual(first.Id, rebuilt.Id);
        Assert.True(rebuilt.IsActive);
        Assert.True(Directory.Exists(rebuilt.WorkingCopyPath));
        Assert.True(File.Exists(Path.Combine(rebuilt.WorkingCopyPath, "DustAET.real.exe")));
        Assert.NotEqual(oldWorkingCopy, rebuilt.WorkingCopyPath);
        Assert.True(Directory.Exists(oldWorkingCopy));
        Assert.Equal("old-saves", File.ReadAllText(Path.Combine(first.SavesPath, "keep.sav")));
        Assert.Empty(Directory.GetFiles(rebuilt.SavesPath));

        var profiles = service.GetProfiles("install-1");
        Assert.Equal(2, profiles.Count);
        Assert.Single(profiles.Where(p => p.IsActive));
        Assert.Equal(rebuilt.Id, profiles.Single(p => p.IsActive).Id);
        Assert.False(profiles.Single(p => p.Id == first.Id).IsActive);
        Assert.Equal(beforeSource, Snapshot(install));
    }

    [Fact]
    public void Rebuild_failure_keeps_the_previous_profile_and_cleans_the_new_copy()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging");
        var real = new WorkingCopyBuilder(new WindowsPathInspector(), null);
        var builder = new FailOnSecondCall(real);
        var (service, _) = CreateService(install, builder);

        var first = service.Create("install-1", root);
        var failed = service.Rebuild(first.Id);

        Assert.NotEqual(StagingService.StatusReady, failed.Status);
        var active = service.GetProfiles("install-1").Single(p => p.IsActive);
        Assert.Equal(first.Id, active.Id);
        Assert.True(Directory.Exists(first.WorkingCopyPath));
    }

    [Fact]
    public void Rebuild_is_blocked_while_a_session_is_active()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var active = false;
        var (service, _) = CreateService(install, null, () => active);
        var first = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        active = true;
        var blocked = service.Rebuild(first.Id);

        Assert.NotEqual(StagingService.StatusReady, blocked.Status);
        Assert.Equal(first.Id, service.GetProfiles("install-1").Single(p => p.IsActive).Id);
    }

    [Fact]
    public void Rebuild_blocks_a_concurrent_rebuild()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging");
        var real = new WorkingCopyBuilder(new WindowsPathInspector(), null);
        var gate = new BlockingBuilder(real);
        var (service, _) = CreateService(install, gate);
        var first = service.Create("install-1", root);

        gate.BlockNextCall();
        var task = Task.Run(() => service.Rebuild(first.Id));
        Assert.True(gate.WaitUntilBlocked(TimeSpan.FromSeconds(5)));

        var second = service.Rebuild(first.Id);
        gate.Release();
        var firstResult = task.Result;
        gate.Dispose();

        Assert.NotEqual(StagingService.StatusReady, second.Status);
        Assert.Contains("already running", second.LastError, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(StagingService.StatusReady, firstResult.Status);
    }

    [Fact]
    public void Rebuild_reference_swap_failure_keeps_the_old_profile()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging");
        var (service, settings) = CreateService(install);
        var first = service.Create("install-1", root);
        settings.ThrowOnSave = true;

        var failed = service.Rebuild(first.Id);

        Assert.NotEqual(StagingService.StatusReady, failed.Status);
        settings.ThrowOnSave = false;
        var active = service.GetProfiles("install-1").Single(p => p.IsActive);
        Assert.Equal(first.Id, active.Id);
        Assert.True(Directory.Exists(first.WorkingCopyPath));
    }

    [Fact]
    public void Rebuild_rejects_unknown_profiles()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var (service, _) = CreateService(install);
        var failed = service.Rebuild("missing");
        Assert.NotEqual(StagingService.StatusReady, failed.Status);
        Assert.Contains("not found", failed.LastError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Rebuild_integrity_failure_keeps_the_previous_profile()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging");
        var real = new WorkingCopyBuilder(new WindowsPathInspector(), null);
        var builder = new CorruptOnSecondCall(real);
        var (service, _) = CreateService(install, builder);

        var first = service.Create("install-1", root);
        var failed = service.Rebuild(first.Id);

        Assert.NotEqual(StagingService.StatusReady, failed.Status);
        var active = service.GetProfiles("install-1").Single(p => p.IsActive);
        Assert.Equal(first.Id, active.Id);
        Assert.True(Directory.Exists(first.WorkingCopyPath));
    }
    [Fact]
    public void Rebuild_hash_manifest_failure_keeps_the_previous_profile()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging");
        var real = new WorkingCopyBuilder(new WindowsPathInspector(), null);
        var builder = new HashFailureBuilder(real);
        var (service, _) = CreateService(install, builder);

        var first = service.Create("install-1", root);
        var failed = service.Rebuild(first.Id);

        Assert.NotEqual(StagingService.StatusReady, failed.Status);
        var active = service.GetProfiles("install-1").Single(p => p.IsActive);
        Assert.Equal(first.Id, active.Id);
        Assert.True(Directory.Exists(first.WorkingCopyPath));
    }
    private static string Snapshot(string root)
    {
        var lines = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => p.Substring(root.Length) + "=" + SeedService.Hash(p) + "|" + new FileInfo(p).Length + "|" + File.GetLastWriteTimeUtc(p).Ticks);
        return string.Join("|", lines);
    }

    private sealed class InMemorySettings : ISettingsService
    {
        public AsherSettings Current { get; private set; } = new();
        public bool ThrowOnSave;
        public bool LastWriteGameplayConfig;

        public AsherSettings Load() => Current;

        public void Save(AsherSettings settings) => Save(settings, true);

        public void Save(AsherSettings settings, bool writeGameplayConfig)
        {
            if (ThrowOnSave) throw new IOException("settings save failed");
            Current = settings;
            LastWriteGameplayConfig = writeGameplayConfig;
        }

        public void MarkAsInstalled(string gameFolderPath, string gameVersion) { }
        public void MarkAsUninstalled() { }
    }

    private sealed class FailOnSecondCall : IWorkingCopyBuilder
    {
        private readonly IWorkingCopyBuilder _inner;
        private int _calls;

        public FailOnSecondCall(IWorkingCopyBuilder inner) => _inner = inner;

        public WorkingCopyResult Build(WorkingCopyRequest request)
        {
            _calls++;
            if (_calls >= 2)
            {
                return new WorkingCopyResult
                {
                    Success = false,
                    Status = "failed",
                    Message = "forced rebuild failure",
                    Distribution = GameDistribution.Gog
                };
            }
            return _inner.Build(request);
        }
    }

    private sealed class HashFailureBuilder : IWorkingCopyBuilder
    {
        private readonly IWorkingCopyBuilder _inner;
        private int _calls;

        public HashFailureBuilder(IWorkingCopyBuilder inner) => _inner = inner;

        public WorkingCopyResult Build(WorkingCopyRequest request)
        {
            _calls++;
            var result = _inner.Build(request);
            if (_calls >= 2 && result.Success)
            {
                // Occupy the manifest path with a directory so the hash manifest write fails.
                Directory.CreateDirectory(Path.Combine(request.SessionRoot, "hashes.txt"));
            }
            return result;
        }
    }

    private sealed class CorruptOnSecondCall : IWorkingCopyBuilder
    {
        private readonly IWorkingCopyBuilder _inner;
        private int _calls;

        public CorruptOnSecondCall(IWorkingCopyBuilder inner) => _inner = inner;

        public WorkingCopyResult Build(WorkingCopyRequest request)
        {
            _calls++;
            var result = _inner.Build(request);
            if (_calls >= 2 && result.Success)
            {
                File.WriteAllText(Path.Combine(request.DestinationRoot, "DustAET.real.exe"), "corrupted");
            }
            return result;
        }
    }

    private sealed class BlockingBuilder : IWorkingCopyBuilder, IDisposable
    {
        private readonly IWorkingCopyBuilder _inner;
        private readonly ManualResetEventSlim _entered = new(false);
        private readonly ManualResetEventSlim _release = new(true);
        private int _blockNext;

        public BlockingBuilder(IWorkingCopyBuilder inner) => _inner = inner;

        public void BlockNextCall()
        {
            _release.Reset();
            Interlocked.Exchange(ref _blockNext, 1);
            _entered.Reset();
        }

        public bool WaitUntilBlocked(TimeSpan timeout) => _entered.Wait(timeout);

        public void Release() => _release.Set();

        public WorkingCopyResult Build(WorkingCopyRequest request)
        {
            if (Interlocked.Exchange(ref _blockNext, 0) == 1)
            {
                _entered.Set();
                _release.Wait(TimeSpan.FromSeconds(15));
            }
            return _inner.Build(request);
        }

        public void Dispose()
        {
            _release.Set();
            _entered.Dispose();
            _release.Dispose();
        }
    }
}


