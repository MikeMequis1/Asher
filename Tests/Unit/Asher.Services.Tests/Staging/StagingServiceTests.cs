using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Runtime.Staging;
using Asher.Services.Interfaces;
using Asher.Services.Staging;

namespace Asher.Services.Tests;

public sealed class StagingServiceTests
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

    private static string CreateSteamInstall(string root)
    {
        var install = Path.Combine(root, "steam-dust");
        Directory.CreateDirectory(install);
        File.WriteAllText(Path.Combine(install, "DustAET.exe"), "launcher");
        File.WriteAllBytes(Path.Combine(install, "DustAET.real.exe"), new byte[] { 0x4D, 0x5A, 9 });
        File.WriteAllText(Path.Combine(install, "SteamWrapper.dll"), "wrapper");
        File.WriteAllText(Path.Combine(install, "steam_api.dll"), "api");
        return install;
    }

    private static StagingService CreateService(
        TempDirectory temp,
        string installPath,
        out InMemorySettings settings,
        IWorkingCopyBuilder? builder = null,
        Func<bool>? sessionActive = null,
        string installationId = "install-1")
    {
        settings = new InMemorySettings();
        settings.Current.Installations.Add(new GameInstallation
        {
            Id = installationId,
            Path = installPath,
            DisplayName = "Dust",
            Distribution = "GOG",
            AsherState = "installed"
        });
        settings.Current.ActiveInstallationId = installationId;
        return new StagingService(settings, PlatformInfo.Current, builder, sessionActive);
    }

    [Fact]
    public void Creates_gog_staging_and_persists_profile()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out var settings);

        var eligibility = service.CanCreate("install-1");
        Assert.True(eligibility.CanCreate, eligibility.Reason);

        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        Assert.Equal(StagingService.StatusReady, profile.Status);
        Assert.True(profile.FileCount > 0);
        Assert.True(Directory.Exists(profile.WorkingCopyPath));
        Assert.True(File.Exists(Path.Combine(profile.WorkingCopyPath, "DustAET.real.exe")));
        Assert.True(File.Exists(Path.Combine(profile.WorkingCopyPath, "data", "dialogue", "prologue.dsc")));
        Assert.True(Directory.Exists(profile.SavesPath));
        Assert.NotEmpty(profile.SourceFingerprint);
        Assert.NotEmpty(profile.CriticalHashes);
        Assert.False(profile.ExecutionEnabled);
        Assert.Single(settings.Current.StagingProfiles);
        Assert.True(File.Exists(Path.Combine(profile.RootPath, "profile.txt")));

        // Reopening the service must see the persisted profile.
        var reopened = new StagingService(settings, PlatformInfo.Current);
        Assert.Single(reopened.GetProfiles("install-1"));
    }

    [Fact]
    public void Steam_and_unknown_installations_are_rejected()
    {
        using var temp = new TempDirectory();
        var steam = CreateSteamInstall(temp.Root);
        var service = CreateService(temp, steam, out _);

        var steamEligibility = service.CanCreate("install-1");
        Assert.False(steamEligibility.CanCreate);
        Assert.Equal("steam_unsupported", steamEligibility.ReasonCode);

        var unknown = Path.Combine(temp.Root, "unknown");
        Directory.CreateDirectory(unknown);
        File.WriteAllText(Path.Combine(unknown, "DustAET.exe"), "x");
        var unknownSettings = new InMemorySettings();
        unknownSettings.Current.Installations.Add(new GameInstallation
        {
            Id = "unknown-1",
            Path = unknown,
            DisplayName = "Unknown"
        });
        var unknownService = new StagingService(unknownSettings, PlatformInfo.Current);
        var unknownEligibility = unknownService.CanCreate("unknown-1");
        Assert.False(unknownEligibility.CanCreate);
        Assert.Equal("distribution_unknown", unknownEligibility.ReasonCode);
    }

    [Fact]
    public void Creates_multiple_named_profiles_and_uses_configured_default_root()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var configuredRoot = Path.Combine(temp.Root, "custom-root");
        var service = CreateService(temp, install, out var settings);
        settings.Current.StagingRootPath = configuredRoot;

        var first = service.Create("install-1", null, "Main run");
        var second = service.Create("install-1", null, "Main run");

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal("Main run", first.DisplayName);
        Assert.Equal("Main run (2)", second.DisplayName);
        Assert.Equal(StagingService.StatusReady, second.Status);
        Assert.StartsWith(
            Path.GetFullPath(configuredRoot),
            Path.GetFullPath(second.RootPath),
            StringComparison.OrdinalIgnoreCase);
        var profiles = service.GetProfiles("install-1");
        Assert.Equal(2, profiles.Count);
        Assert.Single(profiles, profile => profile.IsActive);
        Assert.Equal(second.Id, profiles.Single(profile => profile.IsActive).Id);
    }

    [Fact]
    public void Source_changes_mark_the_staging_outdated()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out _);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        File.WriteAllText(Path.Combine(install, "data", "dialogue", "prologue.dsc"), "changed after staging");

        var validation = service.Validate(profile.Id);
        Assert.Equal(StagingService.StatusOutdated, validation.Status);
        Assert.True(validation.SourceChanged);
        Assert.True(validation.CopyIntact);
        Assert.Contains("changed", validation.Diagnosis);
        Assert.Equal(StagingService.StatusOutdated, service.GetProfiles("install-1").Single().Status);
    }

    [Fact]
    public void Modified_working_copy_is_corrupted()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out _);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        File.WriteAllText(Path.Combine(profile.WorkingCopyPath, "DustAET.real.exe"), "tampered");

        var validation = service.Validate(profile.Id);
        Assert.Equal(StagingService.StatusCorrupted, validation.Status);
        Assert.False(validation.CopyIntact);
    }

    [Fact]
    public void Missing_working_copy_file_is_incomplete()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out _);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        File.Delete(Path.Combine(profile.WorkingCopyPath, "Asher", "Asher.Runtime.dll"));

        var validation = service.Validate(profile.Id);
        Assert.Equal(StagingService.StatusIncomplete, validation.Status);
    }

    [Fact]
    public void Copy_failure_marks_the_profile_failed_and_never_ready()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out var settings, new FailingBuilder());

        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        Assert.Equal(StagingService.StatusFailed, profile.Status);
        Assert.Contains("working copy failed", profile.LastError);
        Assert.Equal(StagingService.StatusFailed, settings.Current.StagingProfiles.Single().Status);
    }

    [Fact]
    public void Source_installation_is_never_modified()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var before = SnapshotTree(install);
        var service = CreateService(temp, install, out _);

        service.Create("install-1", Path.Combine(temp.Root, "staging"));
        service.Validate(service.GetProfiles("install-1").Single().Id, full: true);

        Assert.Equal(before, SnapshotTree(install));
    }

    [Fact]
    public void Working_copy_is_physically_independent_from_the_source()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out _);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        Assert.False(profile.WorkingCopyPath.StartsWith(install, StringComparison.OrdinalIgnoreCase));
        File.WriteAllText(Path.Combine(profile.WorkingCopyPath, "Asher", "Asher.Runtime.dll"), "staging-only");
        Assert.Equal("runtime", File.ReadAllText(Path.Combine(install, "Asher", "Asher.Runtime.dll")));
        Assert.Equal(StagingService.StatusCorrupted, service.Validate(profile.Id).Status);
    }

    [Fact]
    public void Removal_requires_confirmation_and_save_policy()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out _);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        Assert.False(service.Remove(profile.Id, confirmed: false, preserveSaves: true).Success);
        Assert.False(service.Remove(profile.Id, confirmed: true, preserveSaves: false).Success);
        Assert.True(Directory.Exists(profile.RootPath));
    }

    [Fact]
    public void Removing_active_profile_promotes_the_remaining_copy()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging");
        var service = CreateService(temp, install, out _);
        var first = service.Create("install-1", root, "First");
        var second = service.Create("install-1", root, "Second");

        Assert.True(service.Remove(second.Id, confirmed: true, preserveSaves: true).Success);

        var remaining = service.GetProfiles("install-1").Single();
        Assert.Equal(first.Id, remaining.Id);
        Assert.True(remaining.IsActive);
    }

    [Fact]
    public void Removal_is_blocked_while_a_session_is_active()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var active = true;
        var service = CreateService(temp, install, out _, sessionActive: () => active);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        var blocked = service.Remove(profile.Id, confirmed: true, preserveSaves: true);
        Assert.False(blocked.Success);
        Assert.Contains("active", blocked.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        active = false;
        var removed = service.Remove(profile.Id, confirmed: true, preserveSaves: true);
        Assert.True(removed.Success, removed.ErrorMessage);
        Assert.False(Directory.Exists(profile.RootPath));
        Assert.True(File.Exists(Path.Combine(install, "DustAET.real.exe")));
        Assert.Empty(service.GetProfiles("install-1"));
    }

    [Fact]
    public void Unknown_profile_validate_returns_missing()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out _);

        Assert.Equal("missing", service.Validate("does-not-exist").Status);
    }

    [Fact]
    public void Staging_operations_never_request_gameplay_config_writes()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out var settings);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));
        Assert.False(settings.LastWriteGameplayConfig);

        service.Validate(profile.Id);
        Assert.False(settings.LastWriteGameplayConfig);
        service.Validate(profile.Id, full: true);
        Assert.False(settings.LastWriteGameplayConfig);
        service.Refresh(profile.Id);
        Assert.False(settings.LastWriteGameplayConfig);

        Assert.True(service.Remove(profile.Id, confirmed: true, preserveSaves: true).Success);
        Assert.False(settings.LastWriteGameplayConfig);
        Assert.True(settings.SaveCount > 0);
    }

    [Fact]
    public void Full_validation_detects_non_critical_content_change_with_preserved_metadata()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out _);
        var root = Path.Combine(temp.Root, "staging");
        var profile = service.Create("install-1", root);

        var copied = Path.Combine(profile.WorkingCopyPath, "data", "dialogue", "prologue.dsc");
        var before = new FileInfo(copied);
        var timestamp = before.LastWriteTimeUtc;
        var length = before.Length;
        var replacement = new string('x', (int)length);
        File.WriteAllText(copied, replacement);
        File.SetLastWriteTimeUtc(copied, timestamp);

        Assert.Equal(length, new FileInfo(copied).Length);

        var fast = service.Validate(profile.Id);
        Assert.Equal(StagingService.StatusReady, fast.Status);

        var full = service.Validate(profile.Id, full: true);
        Assert.Equal(StagingService.StatusCorrupted, full.Status);
        Assert.False(full.CopyIntact);
        Assert.True(full.FilesChecked > 0);
        Assert.Contains("prologue.dsc", full.Message);
    }

    [Fact]
    public void Full_validation_creates_a_baseline_for_legacy_profiles()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out _);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        File.Delete(Path.Combine(profile.RootPath, "hashes.txt"));
        var validation = service.Validate(profile.Id, full: true);

        Assert.Equal(StagingService.StatusReady, validation.Status);
        Assert.True(validation.CopyIntact);
        Assert.Contains("baseline", validation.Diagnosis);
        Assert.True(File.Exists(Path.Combine(profile.RootPath, "hashes.txt")));
    }

    [Fact]
    public void Resolve_folder_returns_the_profile_root_and_rejects_unknown_or_missing()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var root = Path.Combine(temp.Root, "staging area ção 日本");
        var service = CreateService(temp, install, out _);
        var profile = service.Create("install-1", root);

        string path;
        Assert.True(service.ResolveFolder(profile.Id, out path).Success);
        Assert.Equal(Path.GetFullPath(profile.RootPath), Path.GetFullPath(path));

        Assert.False(service.ResolveFolder("missing", out path).Success);

        Directory.Delete(profile.RootPath, true);
        Assert.False(service.ResolveFolder(profile.Id, out path).Success);
    }

    [Fact]
    public void Creating_on_a_steam_installation_fails_even_when_called_directly()
    {
        using var temp = new TempDirectory();
        var steam = CreateSteamInstall(temp.Root);
        var service = CreateService(temp, steam, out var settings);

        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        Assert.Equal(StagingService.StatusFailed, profile.Status);
        Assert.Empty(settings.Current.StagingProfiles);
        Assert.Contains("steam", profile.LastError, StringComparison.OrdinalIgnoreCase);
    }
    [Fact]
    public void Full_validation_detects_unexpected_extra_files()
    {
        using var temp = new TempDirectory();
        var install = CreateGogInstall(temp.Root);
        var service = CreateService(temp, install, out _);
        var profile = service.Create("install-1", Path.Combine(temp.Root, "staging"));

        File.WriteAllText(Path.Combine(profile.WorkingCopyPath, "data", "dialogue", "extra.dsc"), "extra");

        var validation = service.Validate(profile.Id, full: true);
        Assert.Equal(StagingService.StatusCorrupted, validation.Status);
        Assert.Contains("unexpected", validation.Message);
    }
    private static string SnapshotTree(string root)
    {
        var lines = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(p => p.Substring(root.Length) + "=" + SeedService.Hash(p) + "|" + new FileInfo(p).Length + "|" + File.GetLastWriteTimeUtc(p).Ticks);
        return string.Join("|", lines);
    }

    private sealed class InMemorySettings : ISettingsService
    {
        public AsherSettings Current { get; private set; } = new();
        public bool LastWriteGameplayConfig;
        public int SaveCount;

        public AsherSettings Load() => Current;

        public void Save(AsherSettings settings) => Save(settings, true);

        public void Save(AsherSettings settings, bool writeGameplayConfig)
        {
            Current = settings;
            LastWriteGameplayConfig = writeGameplayConfig;
            SaveCount++;
        }

        public void MarkAsInstalled(string gameFolderPath, string gameVersion) { }

        public void MarkAsUninstalled() { }
    }

    private sealed class FailingBuilder : IWorkingCopyBuilder
    {
        public WorkingCopyResult Build(WorkingCopyRequest request)
        {
            return new WorkingCopyResult
            {
                Success = false,
                Status = "failed",
                Message = "forced failure",
                Distribution = GameDistribution.Gog
            };
        }
    }
}






