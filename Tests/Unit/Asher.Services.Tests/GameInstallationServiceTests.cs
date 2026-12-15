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

        var result = await Create().UninstallAsync(game, new Progress<InstallationProgress>());

        Assert.True(result.Success, result.Message);
        Assert.False(File.Exists(Path.Combine(game, "Asher", "Asher.Runtime.dll")));
        Assert.False(File.Exists(Path.Combine(game, "Asher", "Mods", deployment.DefaultModFiles[0])));
        Assert.False(File.Exists(Path.Combine(game, "Asher", "install-files.json")));
        Assert.Equal("user-modified-sdk", File.ReadAllText(Path.Combine(game, "Asher", "Asher.SDK.dll")));
        Assert.True(File.Exists(userMod));
        Assert.True(File.Exists(userGameplay));
        Assert.True(File.Exists(userAudio));
        Assert.True(File.Exists(userLog));
        Assert.True(File.Exists(Path.Combine(game, "Asher", "Asher.Backup", "DustAET.exe")));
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
