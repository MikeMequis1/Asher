using Asher.Core;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

public sealed class RuntimeDeploymentDisabledModsTests
{
    [Fact]
    public void DeployDefaultModsStagesDisabledModsUnderDisabledFolder()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");

        var enabledMod = new WindowsRuntimeDeployment().DefaultModFiles[0];
        var disabledMod = new WindowsRuntimeDeployment().DefaultDisabledModFiles[0];
        temp.WriteFile(Path.Combine("payload", "DefaultMods", enabledMod), string.Empty);
        temp.WriteFile(Path.Combine("payload", "DefaultMods", disabledMod), string.Empty);

        var copied = new WindowsRuntimeDeployment().DeployDefaultMods(game, new[] { source });

        Assert.Equal(2, copied);
        Assert.True(File.Exists(Path.Combine(AsherPaths.GetModsFolderPath(game), enabledMod)));
        Assert.True(File.Exists(Path.Combine(AsherPaths.GetDisabledModsFolderPath(game), disabledMod)));
    }

    [Fact]
    public void DeployDefaultModsDoesNotDuplicateAnAlreadyEnabledOptionalMod()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");

        var disabledMod = new WindowsRuntimeDeployment().DefaultDisabledModFiles[0];
        temp.WriteFile(Path.Combine("payload", "DefaultMods", disabledMod), string.Empty);
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", disabledMod), string.Empty);

        var copied = new WindowsRuntimeDeployment().DeployDefaultMods(game, new[] { source });

        Assert.Equal(0, copied);
        Assert.False(File.Exists(Path.Combine(AsherPaths.GetDisabledModsFolderPath(game), disabledMod)));
    }

    [Fact]
    public void DeployDefaultModsPreservesUserDisabledDefaultPatch()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");
        var deployment = new WindowsRuntimeDeployment();
        var enabledMod = deployment.DefaultModFiles[0];
        temp.WriteFile(Path.Combine("payload", "DefaultMods", enabledMod), string.Empty);
        string disabledPath = Path.Combine(AsherPaths.GetDisabledModsFolderPath(game), enabledMod);
        Directory.CreateDirectory(Path.GetDirectoryName(disabledPath)!);
        File.WriteAllText(disabledPath, "disabled");

        deployment.DeployDefaultMods(game, new[] { source });

        Assert.True(File.Exists(disabledPath));
        Assert.False(File.Exists(Path.Combine(AsherPaths.GetModsFolderPath(game), enabledMod)));
    }

    [Fact]
    public void DeployDefaultModsRemovesLegacyDuplicateAndKeepsEnabledCopy()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var source = temp.CreateDirectory("payload", "DefaultMods");
        var deployment = new WindowsRuntimeDeployment();
        var enabledMod = deployment.DefaultModFiles[0];
        temp.WriteFile(Path.Combine("payload", "DefaultMods", enabledMod), string.Empty);
        string enabledPath = Path.Combine(AsherPaths.GetModsFolderPath(game), enabledMod);
        string disabledPath = Path.Combine(AsherPaths.GetDisabledModsFolderPath(game), enabledMod);
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", enabledMod), "enabled");
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", "disabled", enabledMod), "disabled");

        deployment.DeployDefaultMods(game, new[] { source });

        Assert.True(File.Exists(enabledPath));
        Assert.False(File.Exists(disabledPath));

        var disabledMod = deployment.DefaultDisabledModFiles[0];
        temp.WriteFile(Path.Combine("payload", "DefaultMods", disabledMod), string.Empty);
        string enabledOptionalPath = Path.Combine(AsherPaths.GetModsFolderPath(game), disabledMod);
        string disabledOptionalPath = Path.Combine(AsherPaths.GetDisabledModsFolderPath(game), disabledMod);
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", disabledMod), "enabled");
        temp.WriteFile(Path.Combine("game", "Asher", "Mods", "disabled", disabledMod), "disabled");

        deployment.DeployDefaultMods(game, new[] { source });

        Assert.True(File.Exists(enabledOptionalPath));
        Assert.False(File.Exists(disabledOptionalPath));
    }
}
