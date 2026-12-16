using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Newtonsoft.Json;

namespace Asher.Services.Tests;

public class AsherSettingsTests
{
    [Fact]
    public void WindowsAlwaysWritesPortableSettings()
    {
        var missingBase = Path.Combine(Path.GetTempPath(), "asher-portable-none");

        Assert.True(AsherSettings.ShouldWritePortableSettings(
            new WindowsPlatformInfo(), missingBase));
    }

    [Fact]
    public void LinuxSkipsPortableSettingsWithoutMarker()
    {
        using var temp = new TempDirectory();

        Assert.False(AsherSettings.ShouldWritePortableSettings(
            new LinuxPlatformInfo(), temp.Root));
    }

    [Fact]
    public void LinuxWritesPortableSettingsWithMarker()
    {
        using var temp = new TempDirectory();
        temp.WriteFile(AsherPaths.PortableMarkerFileName, string.Empty);

        Assert.True(AsherSettings.ShouldWritePortableSettings(
            new LinuxPlatformInfo(), temp.Root));
    }

    [Fact]
    public void UserProfileSettingsTakePrecedenceOverPortableMirror()
    {
        var order = AsherSettings.BuildSettingsLoadOrder(
            @"C:\Users\user\AppData\Roaming\Asher\settings.json",
            @"C:\Apps\Asher\settings.json",
            @"C:\Games\Asher\Asher.App\settings.json",
            isolated: false);

        Assert.Equal(
            new[]
            {
                @"C:\Users\user\AppData\Roaming\Asher\settings.json",
                @"C:\Apps\Asher\settings.json",
                @"C:\Games\Asher\Asher.App\settings.json"
            },
            order);
    }

    [Fact]
    public void IsolatedSettingsIgnorePortableMirrorAndLegacyPaths()
    {
        var order = AsherSettings.BuildSettingsLoadOrder(
            @"C:\isolated\settings.json",
            @"C:\Apps\Asher\settings.json",
            @"C:\Games\Asher\Asher.App\settings.json",
            isolated: true);

        Assert.Equal(new[] { @"C:\isolated\settings.json" }, order);
    }

    [Fact]
    public void InstallationsAndActiveIdRoundTripThroughJson()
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
    public void SavePropagatesWriteFailureInsteadOfSwallowingIt()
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
    public void CorruptSettingsArePreservedInsteadOfBeingOverwrittenSilently()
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
    public void ConfigOverrideIgnoresPortableMirrorAndWritesOnlyOverridePath()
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
    public void SaveWritesSettingsAtomicallyWithoutLeftoverTempFiles()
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
