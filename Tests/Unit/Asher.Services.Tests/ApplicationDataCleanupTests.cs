using Asher.Core;
using Asher.Core.Models;
using Asher.Services.Installations;

namespace Asher.Services.Tests;

public sealed class ApplicationDataCleanupTests
{
    [Fact]
    public void CleanAllRemovesSettingsStagingAndProfileDirsButPreservesUnrelatedFiles()
    {
        using var temp = new TempDirectory();
        var configDir = temp.CreateDirectory("roaming", "Asher");
        var localDataDir = temp.CreateDirectory("local", "Asher");
        var hostDir = temp.CreateDirectory("host");
        var customStagingRoot = temp.CreateDirectory("custom-staging");
        var customProfileRoot = temp.CreateDirectory("custom-staging", "install-1", "session-1");

        temp.WriteFile(Path.Combine("roaming", "Asher", "settings.json"), "{}");
        temp.WriteFile(Path.Combine("roaming", "Asher", "settings.json.corrupt-1"), "{}");
        temp.WriteFile(Path.Combine("roaming", "Asher", "settings.json.tmp"), "{}");
        temp.WriteFile(Path.Combine("host", "settings.json"), "{}");
        temp.WriteFile(Path.Combine("host", "settings.json.corrupt-1"), "{}");
        var hostUnrelated = temp.WriteFile(Path.Combine("host", "Asher.Host.exe"), "binary");
        temp.WriteFile(Path.Combine("local", "Asher", "Staging", "default", "session-1", "file.txt"), "x");
        temp.WriteFile(Path.Combine("custom-staging", "install-1", "session-1", "profile.txt"), "profile");
        var customOther = temp.WriteFile(Path.Combine("custom-staging", "other.txt"), "keep");

        var profiles = new[]
        {
            new StagingProfile
            {
                Id = "session-1",
                SourceInstallationId = "install-1",
                RootPath = customProfileRoot
            }
        };

        var report = ApplicationDataCleanup.CleanAll(
            profiles,
            configDirectory: configDir,
            localDataDirectory: localDataDir,
            localSettingsPath: Path.Combine(hostDir, "settings.json"));

        Assert.True(report.Success, report.Describe());
        Assert.False(Directory.Exists(configDir));
        Assert.False(Directory.Exists(localDataDir));
        Assert.False(Directory.Exists(customProfileRoot));
        Assert.False(Directory.Exists(Path.Combine(customStagingRoot, "install-1")));
        Assert.False(File.Exists(Path.Combine(hostDir, "settings.json")));
        Assert.False(File.Exists(Path.Combine(hostDir, "settings.json.corrupt-1")));
        Assert.True(File.Exists(hostUnrelated));
        Assert.True(File.Exists(customOther));
    }

    [Fact]
    public void CleanAllKeepsIsolatedDataRootDirectoryUsable()
    {
        using var temp = new TempDirectory();
        AsherPaths.SetConfigDirectoryOverride(temp.Root);
        try
        {
            temp.WriteFile(AsherPaths.SettingsFileName, "{}");
            temp.WriteFile(Path.Combine(AsherPaths.SettingsFileName + ".corrupt-1"), "{}");
            temp.WriteFile(Path.Combine("Staging", "default", "session-1", "file.txt"), "x");
            var unrelated = temp.WriteFile("unrelated.txt", "keep");

            var report = ApplicationDataCleanup.CleanAll();

            Assert.True(report.Success, report.Describe());
            Assert.True(Directory.Exists(temp.Root));
            Assert.True(File.Exists(unrelated));
            Assert.False(File.Exists(Path.Combine(temp.Root, AsherPaths.SettingsFileName)));
            Assert.False(File.Exists(Path.Combine(temp.Root, AsherPaths.SettingsFileName + ".corrupt-1")));
            Assert.False(Directory.Exists(Path.Combine(temp.Root, "Staging")));
        }
        finally
        {
            AsherPaths.SetConfigDirectoryOverride(null);
        }
    }

    [Fact]
    public void CleanAllReportsLockedFilesInsteadOfSilentlySucceeding()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var temp = new TempDirectory();
        var configDir = temp.CreateDirectory("roaming", "Asher");
        var lockedFile = temp.WriteFile(Path.Combine("roaming", "Asher", "settings.json"), "{}");
        using var stream = new FileStream(lockedFile, FileMode.Open, FileAccess.Read, FileShare.None);

        var report = ApplicationDataCleanup.CleanAll(
            configDirectory: configDir,
            localDataDirectory: temp.CreateDirectory("local", "Asher"));

        Assert.False(report.Success);
        Assert.NotEmpty(report.FailedPaths);
        Assert.Contains(report.FailedPaths, path => path.Contains("settings.json", StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(lockedFile));
    }

    [Fact]
    public void CleanAllPreservesCatalogSettingsWhenSharedDataCleanupFailsAndRetrySucceeds()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var temp = new TempDirectory();
        var configDir = temp.CreateDirectory("roaming", "Asher");
        var localDataDir = temp.CreateDirectory("local", "Asher");
        var settingsPath = temp.WriteFile(Path.Combine("roaming", "Asher", "settings.json"), "{\"Installations\":[{\"Id\":\"install-1\"}]}");
        var lockedFile = temp.WriteFile(Path.Combine("local", "Asher", "Staging", "locked.txt"), "data");

        using (var stream = new FileStream(lockedFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var failed = ApplicationDataCleanup.CleanAll(
                Array.Empty<StagingProfile>(),
                configDirectory: configDir,
                localDataDirectory: localDataDir);

            Assert.False(failed.Success);
            Assert.True(File.Exists(settingsPath));
            Assert.Contains("install-1", File.ReadAllText(settingsPath));
            Assert.True(Directory.Exists(localDataDir));
        }

        var retried = ApplicationDataCleanup.CleanAll(
            Array.Empty<StagingProfile>(),
            configDirectory: configDir,
            localDataDirectory: localDataDir);

        Assert.True(retried.Success, retried.Describe());
        Assert.False(File.Exists(settingsPath));
        Assert.False(Directory.Exists(localDataDir));
    }

    [Fact]
    public void CleanAllPreservesCatalogSettingsWhenStagingProfileCleanupFailsAndRetrySucceeds()
    {
        if (!OperatingSystem.IsWindows())
            return;

        using var temp = new TempDirectory();
        var configDir = temp.CreateDirectory("roaming", "Asher");
        var localDataDir = temp.CreateDirectory("local", "Asher");
        var hostDir = temp.CreateDirectory("host");
        var profileRoot = temp.CreateDirectory("custom-staging", "install-1", "session-1");
        var settingsPath = temp.WriteFile(Path.Combine("roaming", "Asher", "settings.json"), "{}");
        var lockedFile = temp.WriteFile(Path.Combine("custom-staging", "install-1", "session-1", "locked.txt"), "data");
        var localMarker = temp.WriteFile(Path.Combine("local", "Asher", "Staging", "default", "session-1", "file.txt"), "x");
        var profile = new StagingProfile
        {
            Id = "session-1",
            SourceInstallationId = "install-1",
            RootPath = profileRoot
        };

        using (var stream = new FileStream(lockedFile, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var failed = ApplicationDataCleanup.CleanAll(
                new[] { profile },
                configDirectory: configDir,
                localDataDirectory: localDataDir,
                localSettingsPath: Path.Combine(hostDir, "settings.json"));

            Assert.False(failed.Success);
            Assert.True(File.Exists(settingsPath));
            Assert.True(File.Exists(localMarker));
            Assert.True(Directory.Exists(profileRoot));
        }

        var retried = ApplicationDataCleanup.CleanAll(
            new[] { profile },
            configDirectory: configDir,
            localDataDirectory: localDataDir,
            localSettingsPath: Path.Combine(hostDir, "settings.json"));

        Assert.True(retried.Success, retried.Describe());
        Assert.False(File.Exists(settingsPath));
        Assert.False(File.Exists(localMarker));
        Assert.False(Directory.Exists(profileRoot));
    }
}
