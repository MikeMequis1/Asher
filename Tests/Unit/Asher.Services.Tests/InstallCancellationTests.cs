using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Services.Implementations;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

/// <summary>
/// Cancellation is a real protocol operation: the host forwards a CancellationToken into the
/// install service. These tests pin the safe contract: a cancelled install stops before the
/// executable swap, leaving the game untouched and retryable.
/// </summary>
public class InstallCancellationTests
{
    private static GameInstallationService Create() => new(
        new WindowsGameExecutableLayout(),
        new WindowsRuntimeDeployment(),
        new WindowsPlatformInfo());

    private static GameFolderInfo GameAt(string path) => new()
    {
        Path = path,
        IsValid = true,
        Version = "test",
        Source = "test"
    };

    /// <summary>Cancels the token on the first progress report, synchronously.</summary>
    private sealed class CancelOnFirstReport : IProgress<InstallationProgress>
    {
        private readonly CancellationTokenSource _cts;
        private int _reports;

        public CancelOnFirstReport(CancellationTokenSource cts) => _cts = cts;

        public int Reports => _reports;

        public void Report(InstallationProgress value)
        {
            _reports++;
            _cts.Cancel();
        }
    }

    [Fact]
    public async Task Cancelling_during_install_stops_before_the_executable_swap()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "stub");

        using var cts = new CancellationTokenSource();
        var progress = new CancelOnFirstReport(cts);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Create().InstallAsync(GameAt(game), progress, cts.Token));

        Assert.True(progress.Reports > 0);
        Assert.False(File.Exists(Path.Combine(game, "DustAET.real.exe")));
        Assert.False(Directory.Exists(Path.Combine(game, "Asher", "Mods")));
        Assert.True(File.Exists(Path.Combine(game, "DustAET.exe")));
    }

    [Fact]
    public async Task Pre_cancelled_install_does_not_touch_the_game_folder()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.exe"), "stub");

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Create().InstallAsync(GameAt(game), null!, cts.Token));

        Assert.False(Directory.Exists(Path.Combine(game, "Asher")));
        Assert.False(File.Exists(Path.Combine(game, "DustAET.real.exe")));
    }

    [Fact]
    public async Task Pre_cancelled_uninstall_keeps_the_installation()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        temp.WriteFile(Path.Combine("game", "DustAET.real.exe"), "original");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Runtime.dll"), "runtime");

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Create().UninstallAsync(game, null!, cts.Token));

        Assert.True(File.Exists(Path.Combine(game, "DustAET.real.exe")));
        Assert.True(File.Exists(Path.Combine(game, "Asher", "Asher.Runtime.dll")));
    }
}
