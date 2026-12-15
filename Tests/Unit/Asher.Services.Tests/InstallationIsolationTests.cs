using Asher.Core.Platform;
using Asher.Services.Implementations;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

public class InstallationIsolationTests
{
    private static readonly WindowsPlatformInfo Platform = new();

    private static WindowsGameExecutableLayout Layout() => new();

    private static string CreateInstalledGame(TempDirectory temp, string relative, string backupContent)
    {
        var game = temp.CreateDirectory(relative);
        temp.WriteFile(Path.Combine(relative, "DustAET.exe"), "launcher");
        temp.WriteFile(Path.Combine(relative, "DustAET.real.exe"), "real");
        temp.WriteFile(Path.Combine(relative, "Asher", "Asher.Runtime.dll"), string.Empty);
        temp.WriteFile(Path.Combine(relative, "Asher", "Asher.Backup", "DustAET.exe"), backupContent);
        return game;
    }

    [Fact]
    public void RestoreUsesTheBackupOfTheSameInstallation()
    {
        using var temp = new TempDirectory();
        var first = CreateInstalledGame(temp, "first", "first-backup");
        var second = CreateInstalledGame(temp, "second", "second-backup");

        Layout().RestoreOriginalExecutable(first);

        Assert.Equal("first-backup", File.ReadAllText(Path.Combine(first, "DustAET.exe")));
        Assert.Equal("launcher", File.ReadAllText(Path.Combine(second, "DustAET.exe")));
    }

    [Fact]
    public void RestoreOfOneInstallationDoesNotTouchTheOther()
    {
        using var temp = new TempDirectory();
        var first = CreateInstalledGame(temp, "first", "first-backup");
        var second = CreateInstalledGame(temp, "second", "second-backup");

        Layout().RestoreOriginalExecutable(second);

        Assert.Equal("launcher", File.ReadAllText(Path.Combine(first, "DustAET.exe")));
        Assert.True(File.Exists(Path.Combine(first, "DustAET.real.exe")));
        Assert.Equal("second-backup", File.ReadAllText(Path.Combine(second, "DustAET.exe")));
    }

    [Fact]
    public void BackupsAndMarkersAreIndependent()
    {
        using var temp = new TempDirectory();
        var first = CreateInstalledGame(temp, "first", "first-backup");
        var second = CreateInstalledGame(temp, "second", "second-backup");

        var layout = Layout();

        Assert.True(layout.HasRestorableBackup(first));
        Assert.True(layout.HasRestorableBackup(second));
        Assert.NotEqual(
            Path.Combine(first, "Asher", "Asher.Backup", "DustAET.exe"),
            Path.Combine(second, "Asher", "Asher.Backup", "DustAET.exe"));
    }

    [Fact]
    public async Task UninstallRestoresOnlyTheTargetInstallation()
    {
        using var temp = new TempDirectory();
        var first = CreateInstalledGame(temp, "first", "first-backup");
        var second = CreateInstalledGame(temp, "second", "second-backup");

        var service = new GameInstallationService(
            Layout(),
            new WindowsRuntimeDeployment(),
            Platform);

        var result = await service.UninstallAsync(first, new Progress<Asher.Core.Models.InstallationProgress>());

        Assert.True(result.Success);
        Assert.Equal("first-backup", File.ReadAllText(Path.Combine(first, "DustAET.exe")));
        Assert.False(File.Exists(Path.Combine(first, "DustAET.real.exe")));

        Assert.Equal("launcher", File.ReadAllText(Path.Combine(second, "DustAET.exe")));
        Assert.True(File.Exists(Path.Combine(second, "DustAET.real.exe")));
        Assert.Equal("second-backup", File.ReadAllText(Path.Combine(second, "Asher", "Asher.Backup", "DustAET.exe")));
    }
}
