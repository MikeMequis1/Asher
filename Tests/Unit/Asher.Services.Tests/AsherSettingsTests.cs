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
                    Path = @"X:\Games\Dust",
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
        Assert.Equal(@"X:\Games\Dust", installation.Path);
    }

    [Fact]
    public void Save_propagates_write_failure_instead_of_swallowing_it()
    {
        using var temp = new TempDirectory();
        AsherPaths.SetConfigDirectoryOverride(temp.Root);
        try
        {
            Directory.CreateDirectory(Path.Combine(temp.Root, AsherPaths.SettingsFileName));
            var settings = new AsherSettings { Language = "pt-BR" };

            var error = Record.Exception(() => settings.Save());

            Assert.NotNull(error);
        }
        finally
        {
            AsherPaths.SetConfigDirectoryOverride(null);
        }
    }

    [Fact]
    public void Corrupt_settings_are_preserved_instead_of_being_overwritten_silently()
    {
        using var temp = new TempDirectory();
        AsherPaths.SetConfigDirectoryOverride(temp.Root);
        try
        {
            File.WriteAllText(Path.Combine(temp.Root, AsherPaths.SettingsFileName), "{ broken");

            var loaded = AsherSettings.Load();

            Assert.Equal("Light", loaded.Theme);
            Assert.NotEmpty(Directory.GetFiles(temp.Root, AsherPaths.SettingsFileName + ".corrupt-*"));
        }
        finally
        {
            AsherPaths.SetConfigDirectoryOverride(null);
        }
    }

    [Fact]
    public void Config_override_ignores_portable_mirror_and_writes_only_override_path()
    {
        using var temp = new TempDirectory();
        AsherPaths.SetConfigDirectoryOverride(temp.Root);
        try
        {
            Assert.Equal(
                Path.Combine(temp.Root, AsherPaths.SettingsFileName),
                AsherPaths.GetLocalSettingsPath());

            new AsherSettings { Language = "es-ES" }.Save();

            var files = Directory.GetFiles(temp.Root);
            Assert.Equal(
                new[] { Path.Combine(temp.Root, AsherPaths.SettingsFileName) },
                files);
        }
        finally
        {
            AsherPaths.SetConfigDirectoryOverride(null);
        }
    }

    [Fact]
    public void Save_writes_settings_atomically_without_leftover_temp_files()
    {
        using var temp = new TempDirectory();
        AsherPaths.SetConfigDirectoryOverride(temp.Root);
        try
        {
            var settings = new AsherSettings { Language = "pt-BR" };
            settings.Save();

            Assert.True(File.Exists(Path.Combine(temp.Root, AsherPaths.SettingsFileName)));
            Assert.Empty(Directory.GetFiles(temp.Root, "*.tmp"));
        }
        finally
        {
            AsherPaths.SetConfigDirectoryOverride(null);
        }
    }
}
