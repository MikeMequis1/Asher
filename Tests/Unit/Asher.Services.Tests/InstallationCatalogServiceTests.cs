using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Services.Application;
using Asher.Services.Implementations;
using Asher.Services.Installations;
using Asher.Services.Interfaces;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

public class OperationGateTests
{
    [Fact]
    public void Gate_accepts_one_operation_and_reports_busy()
    {
        var gate = new OperationGate();

        Assert.True(gate.TryEnter());
        Assert.True(gate.IsBusy);
        Assert.False(gate.TryEnter());

        gate.Exit();

        Assert.False(gate.IsBusy);
        Assert.True(gate.TryEnter());
        gate.Exit();
    }
}

public class InstallationCatalogServiceTests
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
        InMemorySettings? settings = null,
        OperationGate? gate = null,
        params GameFolderCandidate[] candidates)
    {
        settings ??= new InMemorySettings();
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

    private static string CreateGame(TempDirectory temp, string relative, string distribution)
    {
        var game = temp.CreateDirectory(relative);
        temp.WriteFile(Path.Combine(relative, "DustAET.exe"), string.Empty);
        if (distribution == "Steam")
            temp.WriteFile(Path.Combine(relative, "steam_api.dll"), string.Empty);
        if (distribution == "GOG")
            temp.WriteFile(Path.Combine(relative, "goggame-1207660094.info"), "{}");
        return game;
    }

    private static void MakeInstalled(TempDirectory temp, string relative)
    {
        temp.WriteFile(Path.Combine(relative, "DustAET.real.exe"), string.Empty);
        foreach (var fileName in new WindowsRuntimeDeployment().RequiredRuntimeFiles)
            temp.WriteFile(Path.Combine(relative, "Asher", fileName), string.Empty);
    }

    [Fact]
    public void Scan_adds_steam_and_gog_installations()
    {
        using var temp = new TempDirectory();
        var steam = CreateGame(temp, "steam", "Steam");
        MakeInstalled(temp, "steam");
        var gog = CreateGame(temp, "gog", "GOG");
        MakeInstalled(temp, "gog");
        var service = Create(
            candidates:
            new[]
            {
                new GameFolderCandidate(steam, "Steam"),
                new GameFolderCandidate(gog, "GOG")
            });

        var installations = service.ScanInstallations();

        Assert.Equal(2, installations.Count);
        Assert.Equal(new[] { "Steam", "GOG" }, installations.Select(i => i.Installation.Distribution));
        Assert.Single(installations, i => i.IsActive);
    }

    [Fact]
    public void Scan_skips_duplicate_paths()
    {
        using var temp = new TempDirectory();
        var steam = CreateGame(temp, "steam", "Steam");
        MakeInstalled(temp, "steam");
        var service = Create(
            candidates:
            new[]
            {
                new GameFolderCandidate(steam, "Steam"),
                new GameFolderCandidate(steam, "Installed")
            });

        var installations = service.ScanInstallations();

        Assert.Single(installations);
    }

    [Fact]
    public void Scan_keeps_a_missing_registered_installation()
    {
        using var temp = new TempDirectory();
        var missing = Path.Combine(temp.Root, "gone");
        var settings = new InMemorySettings();
        settings.Current.Installations.Add(new GameInstallation { Id = "old", Path = missing });
        settings.Current.ActiveInstallationId = "old";

        var steam = CreateGame(temp, "steam", "Steam");
        MakeInstalled(temp, "steam");
        var service = Create(settings, candidates: new[] { new GameFolderCandidate(steam, "Steam") });

        var installations = service.ScanInstallations();

        Assert.Equal(2, installations.Count);
        Assert.Contains(installations, i => i.Availability == GameInstallationAvailability.Unavailable);
        Assert.Single(settings.Current.Installations, i => i.Id == "old");
    }

    [Fact]
    public void Scan_does_not_add_vanilla_installations()
    {
        using var temp = new TempDirectory();
        var vanilla = CreateGame(temp, "vanilla", "GOG");
        var service = Create(candidates: new[] { new GameFolderCandidate(vanilla, "GOG") });

        var installations = service.ScanInstallations();

        Assert.Empty(installations);
    }

    [Fact]
    public void Add_manual_invalid_folder_fails()
    {
        using var temp = new TempDirectory();
        var empty = temp.CreateDirectory("empty");
        var service = Create();

        var result = service.AddInstallation(empty);

        Assert.False(result.Success);
        Assert.Empty(service.GetInstallations());
    }

    [Fact]
    public void Add_manual_duplicate_activates_without_creating_a_second_entry()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, "game", "GOG");
        var service = Create();

        Assert.True(service.AddInstallation(game).Success);
        var duplicate = service.AddInstallation(game);

        Assert.True(duplicate.Success);
        Assert.Single(service.GetInstallations());
        Assert.True(service.GetActiveInstallation()!.IsActive);
    }

    [Fact]
    public void Add_existing_installation_activates_it()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first", "Steam");
        var second = CreateGame(temp, "second", "GOG");
        var service = Create();
        service.AddInstallation(first);
        service.AddInstallation(second);

        var result = service.AddInstallation(first);

        Assert.True(result.Success);
        Assert.Equal(first, service.GetActiveInstallation()!.Installation.Path);
    }

    [Fact]
    public void Remove_active_selects_the_next_installation()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first", "Steam");
        var second = CreateGame(temp, "second", "GOG");
        var service = Create();
        service.AddInstallation(first);
        service.AddInstallation(second);
        var active = service.GetActiveInstallation()!;

        var result = service.RemoveInstallation(active.Installation.Id);

        Assert.True(result.Success);
        Assert.Single(service.GetInstallations());
        Assert.Equal(second, service.GetActiveInstallation()!.Installation.Path);
    }

    [Fact]
    public void SetActive_is_rejected_while_the_gate_is_busy()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first", "Steam");
        var second = CreateGame(temp, "second", "GOG");
        var gate = new OperationGate();
        var service = Create(gate: gate);
        service.AddInstallation(first);
        service.AddInstallation(second);
        var target = service.GetInstallations().First(i => i.Installation.Path == first);

        Assert.True(gate.TryEnter());
        var result = service.SetActiveInstallation(target.Installation.Id);
        gate.Exit();

        Assert.False(result.Success);
    }

    [Fact]
    public void MarkUninstalled_active_keeps_the_active_selection()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first", "Steam");
        MakeInstalled(temp, "first");
        var second = CreateGame(temp, "second", "GOG");
        MakeInstalled(temp, "second");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(first);
        service.AddInstallation(second);
        var secondId = service.GetInstallations().First(i => i.Installation.Path == second).Installation.Id;
        Assert.True(service.SetActiveInstallation(secondId).Success);

        var result = service.MarkUninstalled(second);

        Assert.True(result.Success);
        Assert.Equal(secondId, settings.Current.ActiveInstallationId);
        Assert.Equal(second, settings.Current.GameFolderPath);
        Assert.False(settings.Current.IsInstalled);
        Assert.Null(settings.Current.InstallationDate);
        var entry = settings.Current.Installations.Single(i => i.Path == second);
        Assert.Equal("notInstalled", entry.AsherState);
        Assert.Equal(string.Empty, entry.AsherVersion);
        Assert.DoesNotContain(settings.Current.Installations, i => i.Path == second && i.AsherState == "installed");
        Assert.True(service.HasAnyUsableInstallation());
    }

    [Fact]
    public void MarkUninstalled_non_active_preserves_the_active_state()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first", "Steam");
        MakeInstalled(temp, "first");
        var second = CreateGame(temp, "second", "GOG");
        MakeInstalled(temp, "second");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(first);
        service.AddInstallation(second);
        var firstId = service.GetActiveInstallation()!.Installation.Id;
        Assert.True(service.SetActiveInstallation(firstId).Success);
        var installedDate = settings.Current.InstallationDate;

        var result = service.MarkUninstalled(second);

        Assert.True(result.Success);
        Assert.Equal(firstId, settings.Current.ActiveInstallationId);
        Assert.True(settings.Current.IsInstalled);
        Assert.Equal(installedDate, settings.Current.InstallationDate);
        var entry = settings.Current.Installations.Single(i => i.Path == second);
        Assert.Equal("notInstalled", entry.AsherState);
    }

    [Fact]
    public void Reconciliation_persists_the_individual_asher_state()
    {
        using var temp = new TempDirectory();
        var installed = CreateGame(temp, "installed", "Steam");
        MakeInstalled(temp, "installed");
        var vanilla = CreateGame(temp, "vanilla", "GOG");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(installed);
        service.AddInstallation(vanilla);
        foreach (var installation in settings.Current.Installations)
        {
            installation.AsherState = "legacy-unknown";
            installation.AsherVersion = "stale";
        }

        var listed = service.GetInstallations();

        var installedInfo = listed.Single(i => i.Installation.Path == installed);
        var vanillaInfo = listed.Single(i => i.Installation.Path == vanilla);
        Assert.True(installedInfo.AsherInstalled);
        Assert.Equal("installed", installedInfo.Installation.AsherState);
        Assert.False(vanillaInfo.AsherInstalled);
        Assert.Equal("notInstalled", vanillaInfo.Installation.AsherState);
        Assert.Equal("installed", settings.Current.Installations.Single(i => i.Path == installed).AsherState);
    }

    [Fact]
    public void Vanilla_active_does_not_hide_an_installed_installation()
    {
        using var temp = new TempDirectory();
        var installed = CreateGame(temp, "installed", "Steam");
        MakeInstalled(temp, "installed");
        var vanilla = CreateGame(temp, "vanilla", "GOG");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(installed);
        service.AddInstallation(vanilla);
        var vanillaId = service.GetInstallations().Single(i => i.Installation.Path == vanilla).Installation.Id;
        Assert.True(service.SetActiveInstallation(vanillaId).Success);

        var active = service.GetActiveInstallation();

        Assert.False(active!.AsherInstalled);
        Assert.True(service.HasAnyInstalledInstallation());
    }

    [Fact]
    public void MarkUninstalled_keeps_only_that_entry_state_change()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first", "Steam");
        MakeInstalled(temp, "first");
        var second = CreateGame(temp, "second", "GOG");
        MakeInstalled(temp, "second");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(first);
        service.AddInstallation(second);
        service.GetInstallations();

        Assert.True(service.MarkUninstalled(first).Success);

        var firstEntry = settings.Current.Installations.Single(i => i.Path == first);
        var secondEntry = settings.Current.Installations.Single(i => i.Path == second);
        Assert.Equal("notInstalled", firstEntry.AsherState);
        Assert.Equal("installed", secondEntry.AsherState);
        Assert.True(service.HasAnyInstalledInstallation());
        Assert.True(Directory.Exists(first));
        Assert.True(File.Exists(Path.Combine(first, "DustAET.exe")));
    }

    [Fact]
    public void AddInstallation_reuses_an_existing_entry_without_duplicating()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, "game", "Steam");
        var settings = new InMemorySettings();
        var service = Create(settings);
        Assert.True(service.AddInstallation(game).Success);
        var id = service.GetActiveInstallation()!.Installation.Id;

        Assert.True(service.AddInstallation(game).Success);

        var entry = Assert.Single(settings.Current.Installations);
        Assert.Equal(id, entry.Id);
    }

    [Fact]
    public void RemoveInstallation_removes_only_the_catalog_entry()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, "game", "Steam");
        MakeInstalled(temp, "game");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(game);
        var id = service.GetActiveInstallation()!.Installation.Id;
        var save = Path.Combine(game, "save.dat");
        File.WriteAllText(save, "user data");

        Assert.True(service.RemoveInstallation(id).Success);

        Assert.Empty(settings.Current.Installations);
        Assert.False(service.HasAnyUsableInstallation());
        Assert.True(Directory.Exists(game));
        Assert.True(File.Exists(Path.Combine(game, "DustAET.exe")));
        Assert.Equal("user data", File.ReadAllText(save));
    }

    [Fact]
    public void MarkUninstalled_is_idempotent()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, "game", "Steam");
        MakeInstalled(temp, "game");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(game);
        var id = service.GetActiveInstallation()!.Installation.Id;

        Assert.True(service.MarkUninstalled(game).Success);
        Assert.True(service.MarkUninstalled(game).Success);

        var entry = Assert.Single(settings.Current.Installations);
        Assert.Equal(id, entry.Id);
        Assert.Equal("notInstalled", entry.AsherState);
    }

    [Fact]
    public void MarkUninstalled_unknown_path_does_not_change_the_catalog()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, "game", "Steam");
        MakeInstalled(temp, "game");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(game);

        var result = service.MarkUninstalled(Path.Combine(temp.Root, "missing"));

        Assert.True(result.Success);
        var entry = Assert.Single(settings.Current.Installations);
        Assert.Equal("installed", entry.AsherState);
    }

    [Fact]
    public void RemoveInstallation_unknown_id_fails_without_changes()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, "game", "Steam");
        MakeInstalled(temp, "game");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(game);

        var result = service.RemoveInstallation("missing-id");

        Assert.False(result.Success);
        Assert.Single(settings.Current.Installations);
    }

    [Fact]
    public void Safe_uninstall_then_add_reuses_the_same_registration()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, "game", "Steam");
        MakeInstalled(temp, "game");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(game);
        var id = service.GetActiveInstallation()!.Installation.Id;

        Assert.True(service.MarkUninstalled(game).Success);
        Assert.True(service.AddInstallation(game).Success);

        var entry = Assert.Single(settings.Current.Installations);
        Assert.Equal(id, entry.Id);
    }

    [Fact]
    public void Remove_last_installation_clears_the_legacy_path()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, "game", "Steam");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(game);
        var active = service.GetActiveInstallation()!;

        var result = service.RemoveInstallation(active.Installation.Id);

        Assert.True(result.Success);
        Assert.Empty(settings.Current.Installations);
        Assert.Equal(string.Empty, settings.Current.GameFolderPath);
        Assert.False(settings.Current.IsInstalled);
    }

    [Fact]
    public void SetActive_rejects_an_unavailable_installation()
    {
        using var temp = new TempDirectory();
        var game = CreateGame(temp, "game", "Steam");
        var service = Create();
        service.AddInstallation(game);
        var id = service.GetActiveInstallation()!.Installation.Id;
        Directory.Delete(game, recursive: true);

        var result = service.SetActiveInstallation(id);

        Assert.False(result.Success);
    }

    [Fact]
    public void SetActive_updates_the_legacy_path()
    {
        using var temp = new TempDirectory();
        var first = CreateGame(temp, "first", "Steam");
        var second = CreateGame(temp, "second", "GOG");
        var settings = new InMemorySettings();
        var service = Create(settings);
        service.AddInstallation(first);
        service.AddInstallation(second);
        var target = service.GetInstallations().First(i => i.Installation.Path == second);

        var result = service.SetActiveInstallation(target.Installation.Id);

        Assert.True(result.Success);
        Assert.Equal(second, settings.Current.GameFolderPath);
        Assert.Equal(target.Installation.Id, settings.Current.ActiveInstallationId);
    }
}

