using Asher.Core;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

public sealed class RuntimeDeploymentDisabledModsTests
{
    [Fact]
    public void DeployDefaultMods_StagesDisabledModsUnderDisabledFolder()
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
    public void DeployDefaultMods_DoesNotDuplicateAnAlreadyEnabledOptionalMod()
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
}
