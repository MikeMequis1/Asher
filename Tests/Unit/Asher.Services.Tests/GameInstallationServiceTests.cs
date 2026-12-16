using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Services.Implementations;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

public class WindowsInstallStateTests
{
    private static GameInstallationService Create() => new(
        new WindowsGameExecutableLayout(),
        new WindowsRuntimeDeployment(),
        new WindowsPlatformInfo());

    [Fact]
    public void EmptyFolderIsNotInstalled()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");

        var state = Create().GetInstallState(game);

        Assert.Equal(InstallationState.NotInstalled, state.State);
        Assert.False(state.CanUninstall);
        Assert.False(state.CanRestore);
        Assert.Equal(string.Empty, state.Marker);
    }

    [Fact]
    public void RenamedExecutableWithoutRuntimeIsPartialButRestorable()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), string.Empty);

        var state = Create().GetInstallState(game);

        Assert.Equal(InstallationState.Partial, state.State);
        Assert.Equal("DustAET.real.exe", state.Marker);
        Assert.True(state.CanRestore);
        Assert.True(state.CanUninstall);
    }

    [Fact]
    public void RuntimeWithoutRenamedExecutableIsPartialAndNotUninstallable()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Runtime.dll"), string.Empty);

        var state = Create().GetInstallState(game);

        Assert.Equal(InstallationState.Partial, state.State);
        Assert.Equal("Asher.Runtime.dll", state.Marker);
        Assert.False(state.CanRestore);
        Assert.False(state.CanUninstall);
    }

    [Fact]
    public void CompleteLayoutIsInstalled()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), string.Empty);
        foreach (var fileName in new WindowsRuntimeDeployment().RequiredRuntimeFiles)
            temp.WriteFile(Path.Combine("game", "Asher", fileName), string.Empty);

        var state = Create().GetInstallState(game);

        Assert.Equal(InstallationState.Installed, state.State);
        Assert.Equal("DustAET.real.exe", state.Marker);
        Assert.True(state.CanRestore);
        Assert.True(state.CanUninstall);
    }

    [Fact]
    public async Task InstallRefusesPartialLayoutWithoutTouchingTheExecutableOrBackup()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "launcher");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), "real");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Backup", "DustAET.exe"), "original");

        var result = await Create().InstallAsync(new GameFolderInfo
        {
            Path = game,
            IsValid = true,
            Version = "test",
            Source = "test"
        }, new Progress<InstallationProgress>());

        Assert.False(result.Success);
        Assert.Equal("real", File.ReadAllText(Path.Combine(game, "DustAET.real.exe")));
        Assert.Equal("launcher", File.ReadAllText(Path.Combine(game, "DustAET.exe")));
        Assert.Equal("original", File.ReadAllText(Path.Combine(game, "Asher", "Asher.Backup", "DustAET.exe")));
    }

    [Fact]
    public async Task InstallKeepsOriginalExecutableWhenLauncherIsMissingFromPayload()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "original-game");
        var payload = Path.Combine(AppContext.BaseDirectory, "install-payload");
        try
        {
            Directory.CreateDirectory(payload);
            foreach (var fileName in new WindowsRuntimeDeployment().RequiredRuntimeFiles)
                File.WriteAllText(Path.Combine(payload, fileName), "stub");

            var result = await Create().InstallAsync(new GameFolderInfo
            {
                Path = game,
                IsValid = true,
                Version = "test",
                Source = "test"
            }, new Progress<InstallationProgress>());

            Assert.False(result.Success);
            Assert.True(File.Exists(Path.Combine(game, "DustAET.exe")));
            Assert.Equal("original-game", File.ReadAllText(Path.Combine(game, "DustAET.exe")));
            Assert.False(File.Exists(Path.Combine(game, "DustAET.real.exe")));
        }
        finally
        {
            Directory.Delete(payload, recursive: true);
        }
    }

    [Fact]
    public async Task UninstallRestoresPartialInstallationWithRestorableBackup()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "launcher");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), "real");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Backup", "DustAET.exe"), "original");

        var result = await Create().UninstallAsync(game, new Progress<InstallationProgress>());

        Assert.True(result.Success, result.Message);
        Assert.Equal("original", File.ReadAllText(Path.Combine(game, "DustAET.exe")));
        Assert.False(File.Exists(Path.Combine(game, "DustAET.real.exe")));
    }

    [Fact]
    public void BackupAndRestoreRoundTripPreservesOriginalConfig()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var exe = temp.WriteFile(Path.Combine("game", "DustAET.exe"), "original-exe");
        temp.WriteFile(Path.Combine("game", "DustAET.exe.config"), "original-config");

        var layout = new WindowsGameExecutableLayout();
        layout.CreateBackup(game, exe);
        layout.RenameOriginalExecutable(game);
        temp.WriteFile(Path.Combine("game", "DustAET.exe.config"), "launcher-config");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "launcher-exe");

        layout.RemoveLauncherFiles(game);
        layout.RestoreOriginalExecutable(game);

        Assert.Equal("original-exe", File.ReadAllText(Path.Combine(game, "DustAET.exe")));
        Assert.Equal("original-config", File.ReadAllText(Path.Combine(game, "DustAET.exe.config")));
        Assert.False(File.Exists(Path.Combine(game, "DustAET.real.exe")));
        Assert.True(File.Exists(Path.Combine(game, "Asher", "Asher.Backup", "backup_manifest.json")));
    }

    [Fact]
    public void RestoreRemovesLauncherConfigWhenOriginalHadNone()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var exe = temp.WriteFile(Path.Combine("game", "DustAET.exe"), "original-exe");
        var layout = new WindowsGameExecutableLayout();
        layout.CreateBackup(game, exe);
        layout.RenameOriginalExecutable(game);
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "launcher-exe");
        temp.WriteFile(Path.Combine("game", "DustAET.exe.config"), "launcher-config");

        layout.RestoreOriginalExecutable(game);

        Assert.Equal("original-exe", File.ReadAllText(Path.Combine(game, "DustAET.exe")));
        Assert.False(File.Exists(Path.Combine(game, "DustAET.exe.config")));
    }

    [Fact]
    public void RestoreRefusesATamperedBackup()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var exe = temp.WriteFile(Path.Combine("game", "DustAET.exe"), "original-exe");
        var layout = new WindowsGameExecutableLayout();
        layout.CreateBackup(game, exe);
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Backup", "DustAET.exe"), "tampered");

        Assert.Throws<InvalidOperationException>(() => layout.RestoreOriginalExecutable(game));
    }

    [Fact]
    public async Task UninstallRemovesOwnedRuntimeAndPreservesUserData()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "launcher");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), "original");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Backup", "DustAET.exe"), "original");

        var payload = temp.CreateDirectory("payload");
        var deployment = new WindowsRuntimeDeployment();
        foreach (var fileName in deployment.RequiredRuntimeFiles)
            File.WriteAllText(Path.Combine(payload, fileName), "runtime-" + fileName);
        foreach (var fileName in deployment.DefaultModFiles)
            File.WriteAllText(Path.Combine(payload, fileName), "mod-" + fileName);
        deployment.DeployRuntimeFiles(game, payload);
        deployment.DeployDefaultMods(game, new[] { payload });

        var userMod = temp.WriteFile(Path.Combine("game", "Asher", "Mods", "Custom.Mod.dll"), "custom");
        var userGameplay = temp.WriteFile(Path.Combine("game", "Asher", "Mods", "config", "gameplay.json"), "{}");
        var userAudio = temp.WriteFile(Path.Combine("game", "Asher", "Mods", "Audio", "track.wav"), "wav");
        var userLog = temp.WriteFile(Path.Combine("game", "Asher", "AsherLogs", "session.log"), "log");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.SDK.dll"), "user-modified-sdk");
        var contentConfig = temp.WriteFile(Path.Combine("game", "Asher", "patches", "content.json"), "{}");
        var contentV2 = temp.WriteFile(Path.Combine("game", "Asher", "patches", "content-v2.json"), "{}");
        var contentAsset = temp.WriteFile(Path.Combine("game", "Asher", "patches", "assets", "bg.png"), "png");
        var musicConfig = temp.WriteFile(
            Path.Combine("game", "Asher", "Mods", "Asher.Patching.MusicReplacer", "music-replacer.json"),
            "{}");
        var musicAsset = temp.WriteFile(
            Path.Combine("game", "Asher", "Mods", "Asher.Patching.MusicReplacer", "Assets", "theme.wav"),
            "wav");

        var result = await Create().UninstallAsync(game, new Progress<InstallationProgress>());

        Assert.True(result.Success, result.Message);
        Assert.False(File.Exists(Path.Combine(game, "Asher", "Asher.Runtime.dll")));
        Assert.False(File.Exists(Path.Combine(game, "Asher", "Mods", deployment.DefaultModFiles[0])));
        Assert.False(File.Exists(Path.Combine(game, "Asher", "install-files.json")));
        Assert.Equal("user-modified-sdk", File.ReadAllText(Path.Combine(game, "Asher", "Asher.SDK.dll")));
        Assert.False(File.Exists(contentConfig));
        Assert.False(File.Exists(contentV2));
        Assert.False(File.Exists(contentAsset));
        Assert.False(File.Exists(musicConfig));
        Assert.False(File.Exists(musicAsset));
        Assert.True(File.Exists(userMod));
        Assert.True(File.Exists(userGameplay));
        Assert.True(File.Exists(userAudio));
        Assert.True(File.Exists(userLog));
        Assert.True(File.Exists(Path.Combine(game, "Asher", "Asher.Backup", "DustAET.exe")));
    }

    [Fact]
    public async Task UninstallRemovesDefaultModsToggledBetweenEnabledAndDisabled()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "launcher");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), "original");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Backup", "DustAET.exe"), "original");

        var deployment = new WindowsRuntimeDeployment();
        var payload = temp.CreateDirectory("payload");
        foreach (var fileName in deployment.DefaultModFiles.Concat(deployment.DefaultDisabledModFiles))
            temp.WriteFile(Path.Combine("payload", fileName), "mod-" + fileName);
        deployment.DeployDefaultMods(game, new[] { payload });

        var modsFolder = AsherPaths.GetModsFolderPath(game);
        var disabledFolder = AsherPaths.GetDisabledModsFolderPath(game);
        var enabledMod = deployment.DefaultModFiles[0];
        var disabledMod = deployment.DefaultDisabledModFiles[0];
        File.Move(
            Path.Combine(modsFolder, enabledMod),
            Path.Combine(disabledFolder, enabledMod));
        File.Move(
            Path.Combine(disabledFolder, disabledMod),
            Path.Combine(modsFolder, disabledMod));

        var result = await Create().UninstallAsync(game, new Progress<InstallationProgress>());

        Assert.True(result.Success, result.Message);
        Assert.False(File.Exists(Path.Combine(modsFolder, enabledMod)));
        Assert.False(File.Exists(Path.Combine(disabledFolder, enabledMod)));
        Assert.False(File.Exists(Path.Combine(modsFolder, disabledMod)));
        Assert.False(File.Exists(Path.Combine(disabledFolder, disabledMod)));
    }

    [Fact]
    public async Task UninstallCompletelyRemovesEntireAsherFolderAndRestoresExecutable()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "launcher");
        temp.WriteFile(Path.Combine("game", "DustAET.exe.config"), "launcher-config");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), "original");
        temp.WriteFile(Path.Combine("game", "save.dat"), "user save");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Backup", "DustAET.exe"), "original");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Backup", "DustAET.exe.config"), "original-config");
        foreach (var file in new WindowsRuntimeDeployment().RequiredRuntimeFiles)
            temp.WriteFile(Path.Combine("game", "Asher", file), "runtime");
        temp.WriteFile(Path.Combine("game", "Asher", "AsherLogs", "runtime.log"), "log");
        temp.WriteFile(Path.Combine("game", "Asher", "patches", "content.json"), "{}");
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", "config", "gameplay.json"), "{}");
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", "Asher.Patching.MusicReplacer", "music-replacer.json"), "{}");
        temp.WriteFile(Path.Combine("game", "Uninstall-Asher.cmd"), "cmd");
        temp.WriteFile(Path.Combine("game", "Uninstall-Asher.ps1"), "ps1");

        var result = await Create().UninstallCompletelyAsync(game, new Progress<InstallationProgress>());

        Assert.True(result.Success, result.Details);
        Assert.Equal("original", File.ReadAllText(Path.Combine(game, "DustAET.exe")));
        Assert.Equal("original-config", File.ReadAllText(Path.Combine(game, "DustAET.exe.config")));
        Assert.Equal("user save", File.ReadAllText(Path.Combine(game, "save.dat")));
        Assert.False(File.Exists(Path.Combine(game, "DustAET.real.exe")));
        Assert.False(Directory.Exists(Path.Combine(game, "Asher")));
        Assert.False(File.Exists(Path.Combine(game, "Uninstall-Asher.cmd")));
        Assert.False(File.Exists(Path.Combine(game, "Uninstall-Asher.ps1")));
        Assert.Contains(Path.Combine(game, "Asher"), result.Details, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task UninstallCompletelyRemovesResidualAsherFolderFromVanillaGame()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "original-game");
        temp.WriteFile(Path.Combine("game", "Asher", "patches", "content.json"), "{}");
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", "Asher.Patching.MusicReplacer", "music-replacer.json"), "{}");

        var result = await Create().UninstallCompletelyAsync(game, new Progress<InstallationProgress>());

        Assert.True(result.Success, result.Details);
        Assert.Equal("original-game", File.ReadAllText(Path.Combine(game, "DustAET.exe")));
        Assert.False(Directory.Exists(Path.Combine(game, "Asher")));
    }

    [Fact]
    public void RecoveryHelperStopsDevElectronManagerBeforeCleanup()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        new WindowsGameExecutableLayout().InstallRecoveryHelper(game);

        var script = File.ReadAllText(Path.Combine(game, "Uninstall-Asher.ps1"));

        Assert.Contains("Win32_Process", script);
        Assert.Contains("electron.exe", script);
        Assert.Contains("Asher.Electron", script);
        Assert.Contains("Stopping Asher manager process", script);
        Assert.True(
            script.IndexOf("Stopping Asher manager process", StringComparison.Ordinal)
            < script.IndexOf("$targets = @(", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UninstallCompletelyReportsLockedFilesAndRetriesCleanly()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "launcher");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), "original");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Backup", "DustAET.exe"), "original");
        foreach (var file in new WindowsRuntimeDeployment().RequiredRuntimeFiles)
            temp.WriteFile(Path.Combine("game", "Asher", file), "runtime");
        var lockedPath = temp.WriteFile(Path.Combine("game", "Asher", "AsherLogs", "locked.log"), "log");
        var service = Create();

        using (var stream = new FileStream(lockedPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var failed = await service.UninstallCompletelyAsync(game, new Progress<InstallationProgress>());
            Assert.False(failed.Success);
            Assert.Contains("Asher", failed.Details, StringComparison.OrdinalIgnoreCase);
        }

        var retried = await service.UninstallCompletelyAsync(game, new Progress<InstallationProgress>());

        Assert.True(retried.Success, retried.Details);
        Assert.Equal("original", File.ReadAllText(Path.Combine(game, "DustAET.exe")));
        Assert.False(Directory.Exists(Path.Combine(game, "Asher")));
    }
}

public class LinuxInstallStateTests
{
    private static GameInstallationService Create()
    {
        var platform = new LinuxPlatformInfo();
        return new GameInstallationService(
            new LinuxGameExecutableLayout(platform),
            new LinuxRuntimeDeployment(platform),
            platform);
    }

    [Fact]
    public void EmptyFolderIsNotInstalled()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");

        var state = Create().GetInstallState(game);

        Assert.Equal(InstallationState.NotInstalled, state.State);
        Assert.False(state.CanUninstall);
        Assert.False(state.CanRestore);
        Assert.Equal(string.Empty, state.Marker);
    }

    [Fact]
    public void BootstrapWithoutRuntimeIsPartial()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "Asher", "libasher_bootstrap.so"), string.Empty);

        var state = Create().GetInstallState(game);

        Assert.Equal(InstallationState.Partial, state.State);
        Assert.Equal("libasher_bootstrap.so", state.Marker);
        Assert.False(state.CanRestore);
        Assert.True(state.CanUninstall);
    }

    [Fact]
    public void RuntimeWithoutBootstrapIsPartial()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Runtime.dll"), string.Empty);

        var state = Create().GetInstallState(game);

        Assert.Equal(InstallationState.Partial, state.State);
        Assert.Equal("Asher.Runtime.dll", state.Marker);
        Assert.False(state.CanRestore);
        Assert.True(state.CanUninstall);
    }

    [Fact]
    public void CompleteLayoutIsInstalledAndNeverRestorable()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        WriteCompleteRuntime(temp, "game");

        var state = Create().GetInstallState(game);

        Assert.Equal(InstallationState.Installed, state.State);
        Assert.Equal("libasher_bootstrap.so", state.Marker);
        Assert.False(state.CanRestore);
        Assert.True(state.CanUninstall);
    }

    internal static void WriteCompleteRuntime(TempDirectory temp, string gameRelative)
    {
        temp.WriteFile(Path.Combine(gameRelative, "Asher", "libasher_bootstrap.so"), string.Empty);
        temp.WriteFile(Path.Combine(gameRelative, "Asher", "Asher.Runtime.dll"), string.Empty);
        temp.WriteFile(Path.Combine(gameRelative, "Asher", "Asher.SDK.dll"), string.Empty);
        temp.WriteFile(Path.Combine(gameRelative, "Asher", "0Harmony.dll"), string.Empty);
        temp.WriteFile(Path.Combine(gameRelative, "Asher", "THIRD-PARTY-NOTICES.md"), string.Empty);
        temp.WriteFile(
            Path.Combine(gameRelative, "Asher", LinuxRuntimeDeployment.ManifestFileName),
            "{\"schemaVersion\":1}");
    }
}
