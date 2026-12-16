using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Runtime.Staging;
using Asher.Services.Application;
using Asher.Services.Application.Contracts;
using Asher.Services.Hosting;
using Asher.Services.Installations;
using Asher.Services.Interfaces;
using Asher.Services.Staging;

namespace Asher.Services.Tests;

public sealed class StagingSerializationTests
{
    private sealed class InMemorySettings : ISettingsService
    {
        public AsherSettings Current { get; private set; } = new();

        public AsherSettings Load() => Current;

        public void Save(AsherSettings settings) => Save(settings, true);

        public void Save(AsherSettings settings, bool writeGameplayConfig) => Current = settings;

        public void MarkAsInstalled(string gameFolderPath, string gameVersion) { }
        public void MarkAsUninstalled() { }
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
                _release.Wait(TimeSpan.FromSeconds(10));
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
        OperationGate gate,
        IWorkingCopyBuilder? builder = null)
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
        var service = new StagingService(
            settings,
            PlatformInfo.Current,
            builder,
            installer: new StagingTestInstaller(),
            gate: gate);
        return (service, settings);
    }

    [Fact]
    public void SharedGateSerializesCreateRemoveRebuildValidateWithOtherMutations()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var gate = new OperationGate();
        var (service, settings) = CreateService(install, gate);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));
        var profilesBefore = settings.Current.StagingProfiles.Count;

        Assert.True(gate.TryEnter());
        try
        {
            var create = service.Create("install-1", Path.Combine(temp.Root, "staging-blocked"));
            Assert.Equal(StagingService.StatusFailed, create.Status);
            Assert.Contains("already running", create.LastError, StringComparison.OrdinalIgnoreCase);

            var remove = service.Remove(profile.Id, confirmed: true, preserveSaves: true);
            Assert.False(remove.Success);
            Assert.Contains("already running", remove.ErrorMessage, StringComparison.OrdinalIgnoreCase);

            var rebuild = service.Rebuild(profile.Id);
            Assert.Equal(StagingService.StatusFailed, rebuild.Status);
            Assert.Contains("already running", rebuild.LastError, StringComparison.OrdinalIgnoreCase);

            var validate = service.Validate(profile.Id);
            Assert.Equal(StagingService.StatusFailed, validate.Status);
            Assert.Contains("already running", validate.Message, StringComparison.OrdinalIgnoreCase);

            Assert.Equal(profilesBefore, settings.Current.StagingProfiles.Count);
            Assert.True(Directory.Exists(profile.RootPath));
        }
        finally
        {
            gate.Exit();
        }

        Assert.True(service.Remove(profile.Id, confirmed: true, preserveSaves: true).Success);
        Assert.Empty(settings.Current.StagingProfiles);
    }

    [Fact]
    public async Task ConcurrentCreateBlocksRemoveAndRebuild()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging");
        var gate = new OperationGate();
        using var builder = new BlockingBuilder(new WorkingCopyBuilder(new WindowsPathInspector(), null));
        var (service, settings) = CreateService(install, gate, builder);
        var existing = service.Create("install-1", root, "Existing");

        builder.BlockNextCall();
        var createTask = Task.Run(() => service.Create("install-1", root, "Concurrent"));
        Assert.True(builder.WaitUntilBlocked(TimeSpan.FromSeconds(5)));

        try
        {
            var remove = service.Remove(existing.Id, confirmed: true, preserveSaves: true);
            Assert.False(remove.Success);
            Assert.Contains("already running", remove.ErrorMessage, StringComparison.OrdinalIgnoreCase);

            var rebuild = service.Rebuild(existing.Id);
            Assert.Equal(StagingService.StatusFailed, rebuild.Status);
            Assert.Contains("already running", rebuild.LastError, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            builder.Release();
        }

        var created = await createTask;
        Assert.True(created.Status == StagingService.StatusReady, created.LastError);
        Assert.Equal(2, settings.Current.StagingProfiles.Count);
        Assert.Contains(settings.Current.StagingProfiles, p => p.Id == existing.Id);
        Assert.Contains(settings.Current.StagingProfiles, p => p.Id == created.Id);
        Assert.True(service.Remove(existing.Id, confirmed: true, preserveSaves: true).Success);
    }

    [Fact]
    public async Task ConcurrentRebuildBlocksRemove()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging");
        var gate = new OperationGate();
        using var builder = new BlockingBuilder(new WorkingCopyBuilder(new WindowsPathInspector(), null));
        var (service, settings) = CreateService(install, gate, builder);
        var existing = service.Create("install-1", root);

        builder.BlockNextCall();
        var rebuildTask = Task.Run(() => service.Rebuild(existing.Id));
        Assert.True(builder.WaitUntilBlocked(TimeSpan.FromSeconds(5)));

        try
        {
            var remove = service.Remove(existing.Id, confirmed: true, preserveSaves: true);
            Assert.False(remove.Success);
            Assert.Contains("already running", remove.ErrorMessage, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(settings.Current.StagingProfiles, p => p.Id == existing.Id);
        }
        finally
        {
            builder.Release();
        }

        var rebuilt = await rebuildTask;
        Assert.True(rebuilt.Status == StagingService.StatusReady, rebuilt.LastError);
        Assert.Contains(settings.Current.StagingProfiles, p => p.Id == existing.Id);
        Assert.Contains(settings.Current.StagingProfiles, p => p.Id == rebuilt.Id);
    }

    [Fact]
    public async Task SaveSettingsIsRejectedWhileStagingHoldsTheSharedGate()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        using var builder = new BlockingBuilder(new WorkingCopyBuilder(new WindowsPathInspector(), null));
        var applicationServices = ApplicationServices.Create();
        var application = new AsherApplication(applicationServices);
        var (staging, _) = CreateService(install, applicationServices.OperationGate, builder);

        builder.BlockNextCall();
        var createTask = Task.Run(() => staging.Create("install-1", Path.Combine(temp.Root, "staging")));
        Assert.True(builder.WaitUntilBlocked(TimeSpan.FromSeconds(5)));

        try
        {
            var result = application.SaveSettings(new ApplicationSettingsDto());
            Assert.False(result.Success);
            Assert.Equal("operation_in_progress", result.ErrorCode);
        }
        finally
        {
            builder.Release();
        }

        var profile = await createTask;
        Assert.True(profile.Status == StagingService.StatusReady, profile.LastError);
        Assert.False(applicationServices.OperationGate.IsBusy);
    }
}
