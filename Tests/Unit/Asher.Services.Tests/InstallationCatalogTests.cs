using Asher.Core;
using Asher.Core.Installations;
using Asher.Core.Models;
using Asher.Core.Platform;

namespace Asher.Services.Tests;

public class InstallationCatalogTests
{
    private static readonly WindowsPlatformInfo Windows = new();

    [Fact]
    public void Legacy_path_is_migrated_to_an_installation()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), string.Empty);

        var settings = new AsherSettings { GameFolderPath = game };

        InstallationCatalog.Normalize(settings, StringComparer.OrdinalIgnoreCase);

        var installation = Assert.Single(settings.Installations);
        Assert.Equal(Path.GetFullPath(game), installation.Path);
        Assert.Equal(installation.Id, settings.ActiveInstallationId);
        Assert.Equal(installation.Path, settings.GameFolderPath);
    }

    [Fact]
    public void Legacy_path_migrates_the_individual_asher_state()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), string.Empty);
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), string.Empty);
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Runtime.dll"), string.Empty);

        var settings = new AsherSettings { GameFolderPath = game };

        InstallationCatalog.Normalize(settings, StringComparer.OrdinalIgnoreCase);

        var installation = Assert.Single(settings.Installations);
        Assert.Equal("installed", installation.AsherState);
    }

    [Fact]
    public void Normalize_does_not_duplicate_the_same_path()
    {
        var settings = new AsherSettings
        {
            Installations =
            {
                new GameInstallation { Id = "a", Path = @"X:\Games\Dust" },
                new GameInstallation { Id = "b", Path = @"x:\games\dust\" }
            },
            ActiveInstallationId = "b"
        };

        InstallationCatalog.Normalize(settings, StringComparer.OrdinalIgnoreCase);

        Assert.Single(settings.Installations);
        Assert.Equal("a", settings.Installations[0].Id);
        Assert.Equal("a", settings.ActiveInstallationId);
    }

    [Fact]
    public void Normalize_recovers_a_missing_active_id()
    {
        var settings = new AsherSettings
        {
            Installations =
            {
                new GameInstallation { Id = "a", Path = @"X:\Games\Dust" }
            },
            ActiveInstallationId = "missing"
        };

        InstallationCatalog.Normalize(settings, StringComparer.OrdinalIgnoreCase);

        Assert.Equal("a", settings.ActiveInstallationId);
    }

    [Fact]
    public void MarkUninstalled_keeps_the_registration_and_clears_the_asher_state()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), string.Empty);
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), string.Empty);
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Runtime.dll"), string.Empty);

        var settings = new AsherSettings();
        InstallationCatalog.MarkInstalled(settings, game, "1.0.0.0", Windows);
        var id = settings.ActiveInstallationId;
        var installedDate = settings.InstallationDate;

        InstallationCatalog.MarkUninstalled(settings, game);

        var installation = Assert.Single(settings.Installations);
        Assert.Equal(id, installation.Id);
        Assert.Equal(id, settings.ActiveInstallationId);
        Assert.Equal(Path.GetFullPath(game), installation.Path);
        Assert.Equal("notInstalled", installation.AsherState);
        Assert.Equal(string.Empty, installation.AsherVersion);
        Assert.False(settings.IsInstalled);
        Assert.Null(settings.InstallationDate);
        Assert.NotEqual(installedDate, settings.InstallationDate);
        Assert.Equal(Path.GetFullPath(game), settings.GameFolderPath);
    }

    [Fact]
    public void Normalize_path_keeps_an_unparseable_path_without_throwing()
    {
        var invalid = "X:\\bad\0path";

        var normalized = InstallationCatalog.NormalizePath(invalid);

        Assert.Equal(invalid, normalized);
    }

    [Fact]
    public void Unavailable_entry_is_not_removed()
    {
        var missing = Path.Combine(Path.GetTempPath(), "asher-missing-" + Guid.NewGuid().ToString("N"));
        var settings = new AsherSettings
        {
            Installations =
            {
                new GameInstallation { Id = "a", Path = missing }
            }
        };

        InstallationCatalog.Normalize(settings, StringComparer.OrdinalIgnoreCase);

        Assert.Single(settings.Installations);
        Assert.Equal(missing, settings.Installations[0].Path);
        Assert.Equal("a", settings.ActiveInstallationId);
    }
}
