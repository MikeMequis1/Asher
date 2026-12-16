using Asher.Core;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

/// <summary>
/// Asher.Launcher calls StagingLauncher.TryRun at the start of Main, so Asher.Runtime.Staging.dll is
/// a hard dependency of the launcher process, not an optional staging feature.
/// </summary>
public sealed class WindowsRuntimeDeploymentTests
{
    [Fact]
    public void RequiredRuntimeFilesIncludesStagingAssemblyUsedByLauncherMain()
    {
        Assert.Contains(
            "Asher.Runtime.Staging.dll",
            new WindowsRuntimeDeployment().RequiredRuntimeFiles);
    }

    /// <summary>
    /// 0Harmony is distributed as MIT; the notice must travel with it. The others in the list exist
    /// so the failure is unambiguously about the missing notice.
    /// </summary>
    [Fact]
    public void RequiredRuntimeFilesIncludeThirdPartyNotices()
    {
        Assert.Contains("THIRD-PARTY-NOTICES.md", new WindowsRuntimeDeployment().RequiredRuntimeFiles);
    }

    [Fact]
    public void DeployRuntimeFilesFailsWhenNoticesAreMissingFromPayload()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload");
        temp.WriteFile(Path.Combine("payload", "Asher.Runtime.dll"), string.Empty);
        temp.WriteFile(Path.Combine("payload", "Asher.Runtime.Staging.dll"), string.Empty);
        temp.WriteFile(Path.Combine("payload", "Asher.SDK.dll"), string.Empty);
        temp.WriteFile(Path.Combine("payload", "0Harmony.dll"), string.Empty);

        var error = Assert.Throws<FileNotFoundException>(
            () => new WindowsRuntimeDeployment().DeployRuntimeFiles(game, source));

        Assert.Contains("THIRD-PARTY-NOTICES.md", error.Message);
    }

    [Fact]
    public void DeployRuntimeFilesCopiesNoticesNextToHarmony()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload");
        foreach (var fileName in new WindowsRuntimeDeployment().RequiredRuntimeFiles)
            temp.WriteFile(Path.Combine("payload", fileName), string.Empty);

        new WindowsRuntimeDeployment().DeployRuntimeFiles(game, source);

        Assert.True(File.Exists(
            Path.Combine(AsherPaths.GetRuntimeFolderPath(game), "THIRD-PARTY-NOTICES.md")));
    }

    [Fact]
    public void DeployRuntimeFilesFailsWhenStagingAssemblyIsMissingFromPayload()    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload");
        temp.WriteFile(Path.Combine("payload", "Asher.Runtime.dll"), string.Empty);
        temp.WriteFile(Path.Combine("payload", "Asher.SDK.dll"), string.Empty);
        temp.WriteFile(Path.Combine("payload", "0Harmony.dll"), string.Empty);

        var error = Assert.Throws<FileNotFoundException>(
            () => new WindowsRuntimeDeployment().DeployRuntimeFiles(game, source));

        Assert.Contains("Asher.Runtime.Staging.dll", error.Message);
    }

    [Fact]
    public void IsRuntimeInstalledAcceptsLegacyCoreFilesAndRequiresAllOfThem()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var deployment = new WindowsRuntimeDeployment();
        var asherFolder = AsherPaths.GetRuntimeFolderPath(game);

        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Runtime.dll"), string.Empty);
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.SDK.dll"), string.Empty);
        temp.WriteFile(Path.Combine("game", "Asher", "0Harmony.dll"), string.Empty);
        Assert.True(deployment.IsRuntimeInstalled(game));

        File.Delete(Path.Combine(asherFolder, "0Harmony.dll"));
        Assert.False(deployment.IsRuntimeInstalled(game));
    }

    [Fact]
    public void DeployRuntimeFilesRejectsModernHarmonyAssembly()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload");
        var deployment = new WindowsRuntimeDeployment();
        foreach (var fileName in deployment.RequiredRuntimeFiles)
            temp.WriteFile(Path.Combine("payload", fileName), string.Empty);
        File.Copy(
            typeof(System.Text.Json.JsonDocument).Assembly.Location,
            Path.Combine(source, "0Harmony.dll"),
            overwrite: true);

        var error = Assert.Throws<InvalidOperationException>(
            () => deployment.DeployRuntimeFiles(game, source));

        Assert.Contains("0Harmony.dll", error.Message);
    }

    [Fact]
    public void FreshDefaultsEnableOnlyRequestedPatches()
    {
        var deployment = new WindowsRuntimeDeployment();

        Assert.Equal(
            new[]
            {
                // SessionState is a hidden dependency of Rich Presence.
                "Asher.Patching.FullscreenSwitch.dll",
                "Asher.Patching.RichPresence.dll",
                "Asher.Patching.SessionState.dll",
                "Asher.Patching.SwitchLang.dll"
            },
            deployment.DefaultModFiles.OrderBy(name => name, StringComparer.Ordinal).ToArray());
        Assert.Empty(deployment.DefaultModFiles.Intersect(
            deployment.DefaultDisabledModFiles, StringComparer.OrdinalIgnoreCase));
        Assert.Contains("Asher.Patching.ContentPatcher.dll", deployment.DefaultDisabledModFiles);
        Assert.Contains("Asher.Patching.MusicReplacer.dll", deployment.DefaultDisabledModFiles);
        Assert.Contains("Asher.Patching.MuteVoiceActing.dll", deployment.DefaultDisabledModFiles);
        Assert.DoesNotContain("Asher.Patching.RichPresence.dll", deployment.RequiredRuntimeFiles);
    }

    [Fact]
    public void DeployDefaultModsCopiesEveryListedMod()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");
        var deployment = new WindowsRuntimeDeployment();

        foreach (var fileName in deployment.DefaultModFiles)
            temp.WriteFile(Path.Combine("payload", "DefaultMods", fileName), string.Empty);
        foreach (var fileName in deployment.DefaultDisabledModFiles)
            temp.WriteFile(Path.Combine("payload", "DefaultMods", fileName), string.Empty);

        var copied = deployment.DeployDefaultMods(game, new[] { source });

        Assert.Equal(
            deployment.DefaultModFiles.Count + deployment.DefaultDisabledModFiles.Count,
            copied);
        Assert.True(File.Exists(Path.Combine(
            AsherPaths.GetModsFolderPath(game), "Asher.Patching.RichPresence.dll")));
        Assert.False(File.Exists(Path.Combine(
            AsherPaths.GetModsFolderPath(game), "Asher.Patching.MuteVoiceActing.dll")));
        Assert.True(File.Exists(Path.Combine(
            AsherPaths.GetDisabledModsFolderPath(game), "Asher.Patching.MuteVoiceActing.dll")));
        Assert.True(File.Exists(Path.Combine(
            AsherPaths.GetDisabledModsFolderPath(game), "Asher.Patching.ContentPatcher.dll")));
        Assert.True(File.Exists(Path.Combine(
            AsherPaths.GetDisabledModsFolderPath(game), "Asher.Patching.MusicReplacer.dll")));
    }

    [Fact]
    public void DeployDefaultModsCopiesAudioNativeDependencyIntoSupportFolder()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");
        var deployment = new WindowsRuntimeDeployment();
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.MusicReplacer.dll"), string.Empty);
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.MusicReplacer", "FAudio.dll"), "native");

        deployment.DeployDefaultMods(game, new[] { source });

        Assert.True(File.Exists(Path.Combine(
            AsherPaths.GetModsFolderPath(game), "Asher.Patching.MusicReplacer", "FAudio.dll")));
    }

    [Fact]
    public void DeployDefaultModsDoesNotOverwriteUserMusicConfig()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");
        var deployment = new WindowsRuntimeDeployment();
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.MusicReplacer.dll"), string.Empty);
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.MusicReplacer", "FAudio.dll"), "native");
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.MusicReplacer", "music-replacer.json"), "payload");
        var mods = temp.CreateDirectory("game", "Asher", "Mods", "Asher.Patching.MusicReplacer");
        var config = Path.Combine(mods, "music-replacer.json");
        File.WriteAllText(config, "user");

        deployment.DeployDefaultMods(game, new[] { source });

        Assert.Equal("user", File.ReadAllText(config));
    }

    [Fact]
    public void DeployDefaultModsMigratesLegacyAudioLayoutAndRetiresOldModule()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");
        var deployment = new WindowsRuntimeDeployment();
        foreach (var fileName in deployment.DefaultModFiles)
            temp.WriteFile(Path.Combine("payload", "DefaultMods", fileName), string.Empty);
        foreach (var fileName in deployment.DefaultDisabledModFiles)
            temp.WriteFile(Path.Combine("payload", "DefaultMods", fileName), string.Empty);
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.MusicReplacer", "FAudio.dll"), "native");
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.MusicReplacer", "LICENSE"), "license");
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.MusicReplacer", "THIRD-PARTY-NOTICES.md"), "notice");

        string modsDir = AsherPaths.GetModsFolderPath(game);
        Directory.CreateDirectory(modsDir);
        string disabledDir = AsherPaths.GetDisabledModsFolderPath(game);
        Directory.CreateDirectory(disabledDir);
        File.WriteAllText(Path.Combine(modsDir, "Asher.Patching.Audio.dll"), "old-dll");
        File.WriteAllText(Path.Combine(disabledDir, "Asher.Patching.Audio.dll"), "old-disabled");
        string legacyDir = Path.Combine(modsDir, "Asher.Patching.Audio");
        Directory.CreateDirectory(Path.Combine(legacyDir, "Assets"));
        File.WriteAllText(Path.Combine(legacyDir, "audio.json"), "user-config");
        File.WriteAllText(Path.Combine(legacyDir, "Assets", "theme.wav"), "asset");

        deployment.DeployDefaultMods(game, new[] { source });

        Assert.False(File.Exists(Path.Combine(modsDir, "Asher.Patching.Audio.dll")));
        Assert.False(File.Exists(Path.Combine(disabledDir, "Asher.Patching.Audio.dll")));
        Assert.True(File.Exists(Path.Combine(disabledDir, "Asher.Patching.MusicReplacer.dll")));
        string newDir = Path.Combine(modsDir, "Asher.Patching.MusicReplacer");
        Assert.Equal("user-config", File.ReadAllText(Path.Combine(newDir, "music-replacer.json")));
        Assert.Equal("asset", File.ReadAllText(Path.Combine(newDir, "Assets", "theme.wav")));
        Assert.False(Directory.Exists(legacyDir));
    }

    [Fact]
    public void DeployDefaultModsMergesLegacyConfigIntoExistingNewFolderWithoutOverwriting()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");
        var deployment = new WindowsRuntimeDeployment();
        foreach (var fileName in deployment.DefaultModFiles)
            temp.WriteFile(Path.Combine("payload", "DefaultMods", fileName), string.Empty);
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.MusicReplacer", "FAudio.dll"), "native");

        string modsDir = AsherPaths.GetModsFolderPath(game);
        Directory.CreateDirectory(modsDir);
        string legacyDir = Path.Combine(modsDir, "Asher.Patching.Audio");
        Directory.CreateDirectory(Path.Combine(legacyDir, "Assets"));
        File.WriteAllText(Path.Combine(legacyDir, "audio.json"), "legacy");
        File.WriteAllText(Path.Combine(legacyDir, "Assets", "old.wav"), "old-asset");
        string newDir = Path.Combine(modsDir, "Asher.Patching.MusicReplacer");
        Directory.CreateDirectory(newDir);
        File.WriteAllText(Path.Combine(newDir, "music-replacer.json"), "current");

        deployment.DeployDefaultMods(game, new[] { source });

        Assert.Equal("current", File.ReadAllText(Path.Combine(newDir, "music-replacer.json")));
        Assert.Equal("old-asset", File.ReadAllText(Path.Combine(newDir, "Assets", "old.wav")));
        Assert.False(File.Exists(Path.Combine(modsDir, "Asher.Patching.Audio.dll")));
    }
}
