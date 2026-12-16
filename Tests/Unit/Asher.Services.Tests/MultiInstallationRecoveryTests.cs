using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Services.Implementations;
using Asher.Services.Installations;
using Asher.Services.Interfaces;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

public sealed class MultiInstallationRecoveryTests
{
    private sealed class InMemorySettings : ISettingsService
    {
        public AsherSettings Current { get; set; } = new();
        public AsherSettings Load() => Current;
        public void Save(AsherSettings settings) => Current = settings;
        public void Save(AsherSettings settings, bool writeGameplayConfig) => Current = settings;
        public void MarkAsInstalled(string gameFolderPath, string gameVersion) { }
        public void MarkAsUninstalled() { }
    }

    private sealed class FakeDiscovery : IGameFolderDiscovery
    {
        private readonly GameFolderCandidate[] _candidates;
        public FakeDiscovery(params GameFolderCandidate[] candidates) => _candidates = candidates;
        public IEnumerable<GameFolderCandidate> EnumerateGameFolderCandidates() => _candidates;
    }

    private static readonly WindowsPlatformInfo Platform = new();

    private static InstallationCatalogService Create(
        InMemorySettings settings,
        OperationGate? gate = null,
        params GameFolderCandidate[] candidates)
    {
        var installation = new GameInstallationService(
            new WindowsGameExecutableLayout(),
            new WindowsRuntimeDeployment(),
            Platform);
        return new InstallationCatalogService(
            settings,
            new GameFolderService(new FakeDiscovery(candidates)),
            installation,
            Platform,
            gate ?? new OperationGate());
    }

    private static string CreateGame(TempDirectory temp, string relative, bool installed = true)
    {
        var game = temp.CreateDirectory(relative);
        temp.WriteFile(Path.Combine(relative, "DustAET.exe"), "launcher");
        if (installed)
        {
            temp.WriteFile(Path.Combine(relative, "DustAET.real.exe"), "real");
            foreach (var fileName in new WindowsRuntimeDeployment().RequiredRuntimeFiles)
                temp.WriteFile(Path.Combine(relative, "Asher", fileName), "runtime");
        }
        return game;
    }

    [Fact]
    public void MissingActiveInstallationFallsBackToAnotherValidInstallation()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first");
        var second = CreateGame(temp, "second");
        var settings = new InMemorySettings();
        var service = Create(settings);
        Assert.True(service.AddInstallation(first).Success);
        Assert.True(service.AddInstallation(second).Success);
        var firstId = service.GetActiveInstallation()!.Installation.Id;
        var secondId = settings.Current.Installations.Single(i => i.Path == Path.GetFullPath(second)).Id;
        Assert.Equal(firstId, settings.Current.ActiveInstallationId);

        Directory.Delete(first, recursive: true);
        var listed = service.GetInstallations();

        Assert.Equal(secondId, settings.Current.ActiveInstallationId);
        Assert.Equal(Path.GetFullPath(second), settings.Current.GameFolderPath);
        Assert.Equal(secondId, listed.Single(i => i.IsActive).Installation.Id);
        Assert.Equal("installed", settings.Current.Installations.Single(i => i.Id == secondId).AsherState);
    }

    [Fact]
    public void ExistingDirectoryWithoutExecutableIsNotTreatedAsValidActive()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first");
        var second = CreateGame(temp, "second");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(first);
        service.AddInstallation(second);
        var secondId = settings.Current.Installations.Single(i => i.Path == Path.GetFullPath(second)).Id;

        File.Delete(Path.Combine(first, "DustAET.exe"));

        var active = service.GetActiveInstallation();

        Assert.NotNull(active);
        Assert.Equal(secondId, active!.Installation.Id);
        Assert.Equal(Path.GetFullPath(second), settings.Current.GameFolderPath);
    }

    [Fact]
    public void IncompleteFallbackIsNeverSelectedAutomatically()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first");
        var second = CreateGame(temp, "second", installed: false);
        temp.WriteFile(Path.Combine("second", "DustAET.real.exe"), "partial");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(first);
        service.AddInstallation(second);
        var firstId = settings.Current.ActiveInstallationId;

        File.Delete(Path.Combine(first, "DustAET.exe"));
        File.Delete(Path.Combine(second, "DustAET.exe"));
        var listed = service.GetInstallations();

        Assert.Equal(firstId, settings.Current.ActiveInstallationId);
        Assert.Equal(firstId, listed.Single(i => i.IsActive).Installation.Id);
    }

    [Fact]
    public void RemoveInstallationForCleanupRemovesOnlyTargetProfileMetadataAndPendingOperation()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first");
        var second = CreateGame(temp, "second");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(first);
        service.AddInstallation(second);
        var firstId = settings.Current.Installations.Single(i => i.Path == Path.GetFullPath(first)).Id;
        var secondId = settings.Current.Installations.Single(i => i.Path == Path.GetFullPath(second)).Id;
        settings.Current.StagingProfiles.AddRange(new[]
        {
            new StagingProfile { Id = "stg-a", SourceInstallationId = firstId, RootPath = Path.Combine(temp.Root, "a") },
            new StagingProfile { Id = "stg-b", SourceInstallationId = secondId, RootPath = Path.Combine(temp.Root, "b") }
        });
        settings.Current.PendingUninstalls.AddRange(new[]
        {
            new PendingCompleteUninstall { OperationId = "op-a", InstallationId = firstId },
            new PendingCompleteUninstall { OperationId = "op-b", InstallationId = secondId }
        });

        var result = service.RemoveInstallationForCleanup(firstId, out var catalogEmpty);

        Assert.True(result.Success);
        Assert.False(catalogEmpty);
        Assert.DoesNotContain(settings.Current.Installations, i => i.Id == firstId);
        Assert.Contains(settings.Current.Installations, i => i.Id == secondId);
        Assert.Equal("stg-b", Assert.Single(settings.Current.StagingProfiles).Id);
        Assert.Equal("op-b", Assert.Single(settings.Current.PendingUninstalls).OperationId);
        Assert.Equal(secondId, settings.Current.ActiveInstallationId);
    }

    [Fact]
    public void DetectGameFolderIgnoresExistingButInvalidLegacyPathAndUsesValidCandidate()
    {
        using var temp = new TempDirectory();
        AsherPaths.SetConfigDirectoryOverride(temp.Root);
        try
        {
            var invalid = temp.CreateDirectory("invalid-legacy");
            var valid = temp.CreateDirectory("valid-game");
            temp.WriteFile(Path.Combine("valid-game", "DustAET.exe"), "exe");
            new AsherSettings { GameFolderPath = invalid }.Save();

            var service = new GameFolderService(new FakeDiscovery(
                new GameFolderCandidate(valid, "GOG")));

            var detected = service.DetectGameFolder();

            Assert.True(detected.IsValid);
            Assert.Equal(Path.GetFullPath(valid), detected.Path);
        }
        finally
        {
            AsherPaths.SetConfigDirectoryOverride(null);
        }
    }
}
