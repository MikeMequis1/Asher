using Asher.Core.Installations;
using Asher.Core.Models;
using Asher.Core.Platform;

namespace Asher.Services.Tests;

public class InstallationInspectorTests
{
    private static readonly WindowsPlatformInfo Windows = new();

    [Fact]
    public void ExeFolderIsValid()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), string.Empty);

        Assert.Equal(
            GameInstallationAvailability.Valid,
            InstallationInspector.GetAvailability(game, Windows));
    }

    [Fact]
    public void RealExeWithoutGameExeIsIncomplete()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), string.Empty);

        Assert.Equal(
            GameInstallationAvailability.Incomplete,
            InstallationInspector.GetAvailability(game, Windows));
    }

    [Fact]
    public void MissingFolderIsUnavailable()
    {
        var missing = Path.Combine(Path.GetTempPath(), "asher-missing-" + Guid.NewGuid().ToString("N"));

        Assert.Equal(
            GameInstallationAvailability.Unavailable,
            InstallationInspector.GetAvailability(missing, Windows));
    }

    [Fact]
    public void EmptyFolderIsInvalid()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");

        Assert.Equal(
            GameInstallationAvailability.Invalid,
            InstallationInspector.GetAvailability(game, Windows));
    }

    [Fact]
    public void SteamMarkersAreDetected()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "steam_api.dll"), string.Empty);

        Assert.Equal("Steam", InstallationInspector.DetectDistribution(game, string.Empty));
    }

    [Fact]
    public void GogMarkersAreDetected()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "goggame-1207660094.info"), "{}");

        Assert.Equal("GOG", InstallationInspector.DetectDistribution(game, string.Empty));
    }

    [Fact]
    public void HumbleFolderNamesAreDetected()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory(Path.Combine("Humble Bundle", "Dust"));

        Assert.Equal("Humble", InstallationInspector.DetectDistribution(game, string.Empty));
    }
}
