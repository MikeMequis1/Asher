using Asher.Core.Models;
using Asher.Services.Interfaces;

namespace Asher.Services.Tests;

/// <summary>
/// Minimal fresh-install stand-in used by staging service tests. It writes the current-build
/// marker values into the copy so tests can prove the old GOG Asher files were not copied.
/// </summary>
internal sealed class StagingTestInstaller : IGameInstallationService
{
    public const string RuntimeContent = "fresh-runtime";
    public const string SdkContent = "fresh-sdk";
    public const string HarmonyContent = "fresh-harmony";
    public const string IntroSkipperContent = "fresh-introskipper";
    public const string LauncherContent = "fresh-launcher";

    public Task<InstallationResult> InstallAsync(
        GameFolderInfo gameInfo,
        IProgress<InstallationProgress> progress,
        CancellationToken cancellationToken = default)
    {
        var game = gameInfo.Path;
        var entry = Path.Combine(game, "DustAET.exe");
        var real = Path.Combine(game, "DustAET.real.exe");
        if (!File.Exists(entry))
        {
            return Task.FromResult(new InstallationResult
            {
                Success = false,
                Message = "Fresh staging copy is missing DustAET.exe."
            });
        }

        if (File.Exists(real))
        {
            return Task.FromResult(new InstallationResult
            {
                Success = false,
                Message = "Fresh staging copy already has DustAET.real.exe."
            });
        }

        File.Move(entry, real);
        var asher = Path.Combine(game, "Asher");
        var mods = Path.Combine(asher, "Mods");
        Directory.CreateDirectory(mods);
        Directory.CreateDirectory(Path.Combine(asher, "AsherLogs"));
        File.WriteAllText(Path.Combine(asher, "Asher.Runtime.dll"), RuntimeContent);
        File.WriteAllText(Path.Combine(asher, "Asher.SDK.dll"), SdkContent);
        File.WriteAllText(Path.Combine(asher, "0Harmony.dll"), HarmonyContent);
        File.WriteAllText(Path.Combine(mods, "Asher.Patching.IntroSkipper.dll"), IntroSkipperContent);
        File.WriteAllText(entry, LauncherContent);
        return Task.FromResult(new InstallationResult { Success = true, GameFolderPath = game });
    }

    public Task<InstallationResult> UninstallAsync(
        string gameFolderPath,
        IProgress<InstallationProgress> progress,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new InstallationResult { Success = true, GameFolderPath = gameFolderPath });

    public bool IsInstalled(string gameFolderPath) =>
        File.Exists(Path.Combine(gameFolderPath, "DustAET.real.exe"));

    public bool HasRestorableBackup(string gameFolderPath) =>
        File.Exists(Path.Combine(gameFolderPath, "Asher", "Asher.Backup", "DustAET.exe"));

    public string DescribeInstallState(string gameFolderPath) => string.Empty;

    public InstallStateInfo GetInstallState(string gameFolderPath) => new();
}
