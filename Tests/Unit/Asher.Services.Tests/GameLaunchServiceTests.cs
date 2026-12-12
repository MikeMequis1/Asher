using Asher.Core.Models;
using Asher.Services.Application;
using Asher.Services.Implementations;
using Asher.Services.Interfaces;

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

        public bool TryStart(string executablePath, string workingDirectory, out string? errorMessage)
        {
            Started = executablePath;
            errorMessage = null;
            return true;
        }
    }

    private static GameInstallationInfo Info(string path) => new()
    {
        Installation = new GameInstallation { Id = path, Path = path },
        IsActive = true,
        Availability = GameInstallationAvailability.Valid
    };

    [Fact]
    public void Resolve_uses_the_active_installation()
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
    public void Resolve_does_not_fall_back_when_the_active_is_not_installed()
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
