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
    public void RequiredRuntimeFiles_IncludesStagingAssemblyUsedByLauncherMain()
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
    public void RequiredRuntimeFiles_IncludeThirdPartyNotices()
    {
        Assert.Contains("THIRD-PARTY-NOTICES.md", new WindowsRuntimeDeployment().RequiredRuntimeFiles);
    }

    [Fact]
    public void DeployRuntimeFiles_FailsWhenNoticesAreMissingFromPayload()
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
    public void DeployRuntimeFiles_CopiesNoticesNextToHarmony()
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
    public void DeployRuntimeFiles_FailsWhenStagingAssemblyIsMissingFromPayload()    {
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

    /// <summary>
    /// Rich Presence is an opt-in feature: it is neither a launcher dependency nor a default mod, so
    /// a payload without it is still valid and the manager must not stage it by default.
    /// </summary>
    [Fact]
    public void IsRuntimeInstalled_AcceptsLegacyCoreFilesAndRequiresAllOfThem()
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
    public void DeployRuntimeFiles_RejectsModernHarmonyAssembly()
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
    public void RichPresence_IsNeitherARequiredRuntimeFileNorADefaultMod()
    {
        var deployment = new WindowsRuntimeDeployment();

        Assert.DoesNotContain("Asher.Patching.RichPresence.dll", deployment.RequiredRuntimeFiles);
        Assert.DoesNotContain("Asher.Patching.RichPresence.dll", deployment.DefaultModFiles);
        Assert.DoesNotContain("Asher.Patching.RichPresence.dll", deployment.DefaultDisabledModFiles);
    }

    /// <summary>
    /// Default mods must deploy exactly as listed even when the optional Rich Presence folder entry
    /// is absent from the payload; the count proves nothing else is picked up implicitly.
    /// </summary>
    [Fact]
    public void DeployDefaultMods_SucceedsWithoutOptionalRichPresenceInPayload()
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
        Assert.False(
            File.Exists(Path.Combine(AsherPaths.GetModsFolderPath(game), "Asher.Patching.RichPresence.dll")));
    }

    [Fact]
    public void DeployDefaultMods_CopiesAudioNativeDependencyIntoSupportFolder()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");
        var deployment = new WindowsRuntimeDeployment();
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.Audio.dll"), string.Empty);
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.Audio", "FAudio.dll"), "native");

        deployment.DeployDefaultMods(game, new[] { source });

        Assert.True(File.Exists(Path.Combine(
            AsherPaths.GetModsFolderPath(game), "Asher.Patching.Audio", "FAudio.dll")));
    }

    [Fact]
    public void DeployDefaultMods_DoesNotOverwriteUserAudioConfig()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");
        var deployment = new WindowsRuntimeDeployment();
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.Audio.dll"), string.Empty);
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.Audio", "FAudio.dll"), "native");
        temp.WriteFile(Path.Combine("payload", "DefaultMods", "Asher.Patching.Audio", "audio.json"), "payload");
        var mods = temp.CreateDirectory("game", "Asher", "Mods", "Asher.Patching.Audio");
        var config = Path.Combine(mods, "audio.json");
        File.WriteAllText(config, "user");

        deployment.DeployDefaultMods(game, new[] { source });

        Assert.Equal("user", File.ReadAllText(config));
    }
}
