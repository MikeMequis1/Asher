using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Newtonsoft.Json;

namespace Asher.Services.Tests;

public class AsherSettingsTests
{
    [Fact]
    public void Windows_always_writes_portable_settings()
    {
        var missingBase = Path.Combine(Path.GetTempPath(), "asher-portable-none");

        Assert.True(AsherSettings.ShouldWritePortableSettings(
            new WindowsPlatformInfo(), missingBase));
    }

    [Fact]
    public void Linux_skips_portable_settings_without_marker()
    {
        using var temp = new TempDirectory();

        Assert.False(AsherSettings.ShouldWritePortableSettings(
            new LinuxPlatformInfo(), temp.Root));
    }

    [Fact]
    public void Linux_writes_portable_settings_with_marker()
    {
        using var temp = new TempDirectory();
        temp.WriteFile(AsherPaths.PortableMarkerFileName, string.Empty);

        Assert.True(AsherSettings.ShouldWritePortableSettings(
            new LinuxPlatformInfo(), temp.Root));
    }

    [Fact]
    public void Installations_and_active_id_round_trip_through_json()
    {
        var settings = new AsherSettings
        {
            ActiveInstallationId = "installation-1",
            Installations =
            {
                new GameInstallation
                {
                    Id = "installation-1",
                    DisplayName = "Dust",
                    Path = @"C:\Games\Dust",
                    Distribution = "Steam",
                    Version = "1.0.0.0",
                    AsherState = "installed",
                    AsherVersion = "1.0.0.0",
                    AddedAtUtc = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc)
                }
            }
        };

        var json = JsonConvert.SerializeObject(settings);
        var loaded = JsonConvert.DeserializeObject<AsherSettings>(json);

        Assert.NotNull(loaded);
        Assert.Equal("installation-1", loaded!.ActiveInstallationId);
        var installation = Assert.Single(loaded.Installations);
        Assert.Equal("Steam", installation.Distribution);
        Assert.Equal("installed", installation.AsherState);
        Assert.Equal("1.0.0.0", installation.AsherVersion);
        Assert.Equal(@"C:\Games\Dust", installation.Path);
    }
}
