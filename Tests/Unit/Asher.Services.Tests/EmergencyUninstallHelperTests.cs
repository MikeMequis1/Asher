using Asher.Core.Installations;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

public sealed class EmergencyUninstallHelperTests
{
    [Fact]
    public void RecoveryHelperEmbedsInstallationScopeAndSafePathChecks()
    {
        using var temp = new TempDirectory();
        var first = temp.CreateDirectory("first");
        var second = temp.CreateDirectory("second");
        var layout = new WindowsGameExecutableLayout();

        layout.InstallRecoveryHelper(first);
        layout.InstallRecoveryHelper(second);

        var firstScript = File.ReadAllText(Path.Combine(first, "Uninstall-Asher.ps1"));
        var secondScript = File.ReadAllText(Path.Combine(second, "Uninstall-Asher.ps1"));
        var firstKey = InstallationCatalog.CreatePathId(first);
        var secondKey = InstallationCatalog.CreatePathId(second);

        Assert.Contains(firstKey, firstScript);
        Assert.Contains(Path.GetFullPath(first).Replace("'", "''"), firstScript);
        Assert.Contains("Test-GameScopedPath", firstScript);
        Assert.Contains("Test-ExternalSafePath", firstScript);
        Assert.Contains("canProveSole", firstScript);
        Assert.Contains("refused path outside installation", firstScript);
        Assert.Contains("Shared Asher settings, catalog and staging data were preserved", firstScript);

        Assert.Contains(secondKey, secondScript);
        Assert.DoesNotContain(secondKey, firstScript);
        Assert.NotEqual(firstKey, secondKey);
    }

    [Fact]
    public void RecoveryHelperRefusesToRunFromAnotherInstallationFolder()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        new WindowsGameExecutableLayout().InstallRecoveryHelper(game);
        var script = File.ReadAllText(Path.Combine(game, "Uninstall-Asher.ps1"));

        var checkIndex = script.IndexOf("this helper belongs to a different installation", StringComparison.Ordinal);
        var deleteIndex = script.IndexOf("Remove-WithRetry", StringComparison.Ordinal);
        Assert.True(checkIndex >= 0);
        Assert.True(deleteIndex > checkIndex);
    }
}
