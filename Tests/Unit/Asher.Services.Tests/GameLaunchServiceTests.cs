using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Runtime.Staging;
using Asher.Services.Application;
using Asher.Services.Implementations;
using Asher.Services.Interfaces;
using Asher.Services.Staging;

namespace Asher.Services.Tests;

public class GameLaunchServiceTests
{
    private sealed class StubCatalog : IInstallationCatalogService
    {
        public GameInstallationInfo? Active { get; set; }
        public bool IsBusy => false;
        public bool HasAnyInstalledInstallation() => Active?.AsherInstalled == true;
        public bool HasAnyUsableInstallation() => Active?.Availability == GameInstallationAvailability.Valid;

        public IReadOnlyList<GameInstallationInfo> GetInstallations() =>
            Active == null ? Array.Empty<GameInstallationInfo>() : new[] { Active };

        public IReadOnlyList<GameInstallationInfo> ScanInstallations() => GetInstallations();
        public GameInstallationInfo? GetActiveInstallation() => Active;
        public OperationResult AddInstallation(string folderPath) => OperationResult.Succeeded();
        public OperationResult RemoveInstallation(string installationId) => OperationResult.Succeeded();
        public OperationResult RemoveInstallationForCleanup(string installationId, out bool catalogEmpty)
        {
            catalogEmpty = true;
            return OperationResult.Succeeded();
        }
        public OperationResult SetActiveInstallation(string installationId) => OperationResult.Succeeded();
        public OperationResult MarkInstalled(string folderPath, string gameVersion) => OperationResult.Succeeded();
        public OperationResult MarkUninstalled(string folderPath) => OperationResult.Succeeded();
    }

    private sealed class StubInstallation : IGameInstallationService
    {
        private readonly HashSet<string> _installed;

        public StubInstallation(params string[] installed) => _installed = new(installed);

        public Task<InstallationResult> InstallAsync(GameFolderInfo gameInfo, IProgress<InstallationProgress> progress, CancellationToken cancellationToken = default) =>
            Task.FromResult(new InstallationResult());

        public Task<InstallationResult> UninstallAsync(string gameFolderPath, IProgress<InstallationProgress> progress, CancellationToken cancellationToken = default) =>
            Task.FromResult(new InstallationResult());

        public bool IsInstalled(string gameFolderPath) => _installed.Contains(gameFolderPath);
        public bool HasRestorableBackup(string gameFolderPath) => false;
        public string DescribeInstallState(string gameFolderPath) => string.Empty;
        public InstallStateInfo GetInstallState(string gameFolderPath) => new();
    }

    private sealed class StubFolders : IGameFolderService
    {
        public GameFolderInfo Detected { get; set; } = new();

        public GameFolderInfo DetectGameFolder() => Detected;
        public IReadOnlyList<GameFolderInfo> DetectGameFolders() => new[] { Detected };
        public GameFolderInfo GetInfo(string folderPath) => Detected;
    }

    private sealed class StubLauncher : IGameProcessLauncher
    {
        public string? Started { get; private set; }
        public string? WorkingDirectory { get; private set; }
        public IReadOnlyDictionary<string, string>? Environment { get; private set; }

        public bool TryStart(string executablePath, string workingDirectory, out string? errorMessage)
        {
            Started = executablePath;
            WorkingDirectory = workingDirectory;
            errorMessage = null;
            return true;
        }

        public bool TryStartDetailed(
            string executablePath,
            string workingDirectory,
            IReadOnlyDictionary<string, string>? environment,
            out ProcessLaunchError? error)
        {
            Started = executablePath;
            WorkingDirectory = workingDirectory;
            Environment = environment;
            error = null;
            return true;
        }
    }

    private sealed class InMemorySettings : ISettingsService
    {
        public AsherSettings Current { get; private set; } = new();

        public AsherSettings Load() => Current;

        public void Save(AsherSettings settings) => Save(settings, true);

        public void Save(AsherSettings settings, bool writeGameplayConfig)
        {
            Current = settings;
        }

        public void MarkAsInstalled(string gameFolderPath, string gameVersion) { }
        public void MarkAsUninstalled() { }
    }

    private static GameInstallationInfo Info(string path, string? id = null) => new()
    {
        Installation = new GameInstallation { Id = id ?? path, Path = path },
        IsActive = true,
        Availability = GameInstallationAvailability.Valid
    };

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

    private static (StagingService Service, InMemorySettings Settings) CreateStagingService(
        string installPath,
        string installationId)
    {
        var settings = new InMemorySettings();
        settings.Current.Installations.Add(new GameInstallation
        {
            Id = installationId,
            Path = installPath,
            DisplayName = "Dust",
            Distribution = "GOG",
            AsherState = "installed"
        });
        settings.Current.ActiveInstallationId = installationId;
        return (new StagingService(
            settings,
            PlatformInfo.Current,
            installer: new StagingTestInstaller()), settings);
    }

    [Fact]
    public void ResolveUsesTheActiveInstallation()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var catalog = new StubCatalog { Active = Info(game) };
        var service = new GameLaunchService(
            catalog,
            new StubFolders(),
            new StubInstallation(game),
            new StubLauncher());

        Assert.Equal(game, service.ResolveGameFolderPath());
    }

    [Fact]
    public void LaunchStagingUsesWorkingCopyAndRedirectsSaves()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var (staging, _) = CreateStagingService(install, "install-1");
        var profile = staging.Create("install-1", Path.Combine(temp.Root, "staging"));

        var launcher = new StubLauncher();
        var service = new GameLaunchService(
            new StubCatalog { Active = Info(install, "install-1") },
            new StubFolders(),
            new StubInstallation(install),
            launcher,
            staging);

        var result = service.LaunchStaging(profile.Id);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(
            Path.Combine(profile.WorkingCopyPath, AsherPaths.GameExecutableName),
            launcher.Started);
        Assert.Equal(profile.WorkingCopyPath, launcher.WorkingDirectory);
        Assert.NotNull(launcher.Environment);
        Assert.Equal(
            profile.SavesPath,
            launcher.Environment![StagingLaunchEnvironment.SavesRootVariable]);
        Assert.True(File.Exists(GameplayConfigWriter.GetConfigPath(profile.WorkingCopyPath)));
        Assert.False(File.Exists(GameplayConfigWriter.GetConfigPath(install)));
        Assert.Equal(StagingService.StatusReady, staging.Validate(profile.Id, full: true).Status);
    }

    [Fact]
    public void LaunchStagingWorksEvenWhenTheOriginalIsNotInstalled()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var (staging, _) = CreateStagingService(install, "install-1");
        var profile = staging.Create("install-1", Path.Combine(temp.Root, "staging"));

        var launcher = new StubLauncher();
        var service = new GameLaunchService(
            new StubCatalog { Active = Info(install, "install-1") },
            new StubFolders(),
            new StubInstallation(),
            launcher,
            staging);

        var result = service.LaunchStaging(profile.Id);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(profile.WorkingCopyPath, launcher.WorkingDirectory);
    }

    [Fact]
    public void LaunchGameAlwaysUsesOriginalInstallationEvenWhenAStagingExists()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var (staging, _) = CreateStagingService(install, "install-1");
        staging.Create("install-1", Path.Combine(temp.Root, "staging"));

        var launcher = new StubLauncher();
        var service = new GameLaunchService(
            new StubCatalog { Active = Info(install, "install-1") },
            new StubFolders(),
            new StubInstallation(install),
            launcher,
            staging);

        var result = service.LaunchGame();

        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(Path.Combine(install, AsherPaths.GameExecutableName), launcher.Started);
        Assert.Equal(install, launcher.WorkingDirectory);
        Assert.Null(launcher.Environment);
        Assert.True(File.Exists(GameplayConfigWriter.GetConfigPath(install)));
    }

    [Fact]
    public void ResolveDoesNotFallBackWhenTheActiveIsNotInstalled()
    {
        using var temp = new TempDirectory();
        var active = temp.CreateDirectory("active");
        var other = temp.CreateDirectory("other");
        var catalog = new StubCatalog { Active = Info(active) };
        var folders = new StubFolders
        {
            Detected = new GameFolderInfo { Path = other, IsValid = true }
        };
        var service = new GameLaunchService(
            catalog,
            folders,
            new StubInstallation(other),
            new StubLauncher());

        Assert.Null(service.ResolveGameFolderPath());
    }
}
