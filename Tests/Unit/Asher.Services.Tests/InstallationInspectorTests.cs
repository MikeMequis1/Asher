using Asher.Core.Installations;
using Asher.Core.Models;
using Asher.Core.Platform;

namespace Asher.Services.Tests;

public class InstallationInspectorTests
{
    private static readonly WindowsPlatformInfo Windows = new();

    [Fact]
    public void Exe_folder_is_valid()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), string.Empty);

        Assert.Equal(
            GameInstallationAvailability.Valid,
            InstallationInspector.GetAvailability(game, Windows));
    }

    [Fact]
    public void Real_exe_without_game_exe_is_incomplete()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), string.Empty);

        Assert.Equal(
            GameInstallationAvailability.Incomplete,
            InstallationInspector.GetAvailability(game, Windows));
    }

    [Fact]
    public void Missing_folder_is_unavailable()
    {
        var missing = Path.Combine(Path.GetTempPath(), "asher-missing-" + Guid.NewGuid().ToString("N"));

        Assert.Equal(
            GameInstallationAvailability.Unavailable,
            InstallationInspector.GetAvailability(missing, Windows));
    }

    [Fact]
    public void Empty_folder_is_invalid()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");

        Assert.Equal(
            GameInstallationAvailability.Invalid,
            InstallationInspector.GetAvailability(game, Windows));
    }

    [Fact]
    public void Steam_markers_are_detected()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "steam_api.dll"), string.Empty);

        Assert.Equal("Steam", InstallationInspector.DetectDistribution(game, string.Empty));
    }

    [Fact]
    public void Gog_markers_are_detected()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "goggame-1207660094.info"), "{}");

        Assert.Equal("GOG", InstallationInspector.DetectDistribution(game, string.Empty));
    }

    [Fact]
    public void Humble_folder_names_are_detected()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory(Path.Combine("Humble Bundle", "Dust"));

        Assert.Equal("Humble", InstallationInspector.DetectDistribution(game, string.Empty));
    }
}
