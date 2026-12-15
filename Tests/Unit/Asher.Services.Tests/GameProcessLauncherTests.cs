using System.Diagnostics;
using Asher.Core;
using Asher.Core.Platform;
using Asher.Services.Interfaces;
using Asher.Services.Platform;

namespace Asher.Services.Tests;

public class GameProcessLauncherTests
{
    private sealed class FakeProcessStarter : IProcessStarter
    {
        public ProcessStartInfo? LastStartInfo { get; private set; }
        public Exception? Failure { get; set; }

        public void Start(ProcessStartInfo startInfo)
        {
            if (Failure != null)
                throw Failure;

            LastStartInfo = startInfo;
        }
    }

    private sealed class FakeEnvironmentProvider : IEnvironmentProvider
    {
        private readonly Dictionary<string, string> _values;

        public FakeEnvironmentProvider(Dictionary<string, string>? values = null) =>
            _values = values ?? new Dictionary<string, string>(StringComparer.Ordinal);

        public IReadOnlyDictionary<string, string> GetEnvironmentVariables() => _values;
    }

    private static string CreateInstalledLinuxGame(TempDirectory temp)
    {
        var game = temp.CreateGameFolder("game");
        temp.WriteFile(Path.Combine("game", "Asher", "libasher_bootstrap.so"), "bootstrap");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.Runtime.dll"), "runtime");
        temp.WriteFile(Path.Combine("game", "Asher", "Asher.SDK.dll"), "sdk");
        temp.WriteFile(Path.Combine("game", "Asher", "0Harmony.dll"), "harmony");
        temp.WriteFile(Path.Combine("game", "Asher", "THIRD-PARTY-NOTICES.md"), "notices");
        temp.WriteFile(
            Path.Combine("game", "Asher", LinuxRuntimeDeployment.ManifestFileName),
            "{\"schemaVersion\":1}");
        return game;
    }

    private static (LinuxGameProcessLauncher Launcher, FakeProcessStarter Starter, string Game)
        CreateLinuxLauncher(TempDirectory temp, Dictionary<string, string>? environment = null)
    {
        var platform = new LinuxPlatformInfo();
        var deployment = new LinuxRuntimeDeployment(platform);
        var starter = new FakeProcessStarter();
        var launcher = new LinuxGameProcessLauncher(
            platform,
            deployment,
            starter,
            new FakeEnvironmentProvider(environment));

        return (launcher, starter, CreateInstalledLinuxGame(temp));
    }

    private static string ExecutablePath(string game) => Path.Combine(game, "DustAET");

    private static string BootstrapPath(string game) =>
        AsherPaths.GetBootstrapLibraryPath(game, new LinuxPlatformInfo());

    private const string PreloadPath = "Asher/libasher_bootstrap.so";

    [Fact]
    public void LaunchesNativeExecutableInGameDirectory()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(temp);

        Assert.True(launcher.TryStart(ExecutablePath(game), game, out var error));
        Assert.Null(error);
        Assert.NotNull(starter.LastStartInfo);
        Assert.Equal(ExecutablePath(game), starter.LastStartInfo!.FileName);
        Assert.Equal(game, starter.LastStartInfo.WorkingDirectory);
        Assert.False(starter.LastStartInfo.UseShellExecute);
    }

    [Fact]
    public void LinuxDoesNotInheritHostStdoutOrStderr()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(temp);

        launcher.TryStart(ExecutablePath(game), game, out _);

        Assert.True(starter.LastStartInfo!.RedirectStandardOutput);
        Assert.True(starter.LastStartInfo.RedirectStandardError);
    }

    [Fact]
    public void SetsLdPreloadWhenAbsent()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(temp);

        launcher.TryStart(ExecutablePath(game), game, out _);

        Assert.Equal(PreloadPath, starter.LastStartInfo!.Environment["LD_PRELOAD"]);
    }

    [Fact]
    public void PreloadIsRelativeAndSpaceFree()
    {
        using var temp = new TempDirectory();
        var platform = new LinuxPlatformInfo();
        var starter = new FakeProcessStarter();
        var launcher = new LinuxGameProcessLauncher(
            platform,
            new LinuxRuntimeDeployment(platform),
            starter,
            new FakeEnvironmentProvider());

        var game = temp.CreateGameFolder("Dust An Elysian Tail");
        CreateInstalledLinuxGameIn(game);

        Assert.True(launcher.TryStart(ExecutablePath(game), game, out _));

        var preload = starter.LastStartInfo!.Environment["LD_PRELOAD"];
        Assert.Equal(PreloadPath, preload);
        Assert.DoesNotContain(" ", preload);
        Assert.DoesNotContain(game, preload);
    }

    [Fact]
    public void PrependsExistingLdPreload()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(
            temp,
            new Dictionary<string, string> { ["LD_PRELOAD"] = "/opt/other.so" });

        launcher.TryStart(ExecutablePath(game), game, out _);

        Assert.Equal(
            PreloadPath + ":/opt/other.so",
            starter.LastStartInfo!.Environment["LD_PRELOAD"]);
    }

    [Fact]
    public void DoesNotDuplicateBootstrapInLdPreload()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var platform = new LinuxPlatformInfo();
        var deployment = new LinuxRuntimeDeployment(platform);
        var starter = new FakeProcessStarter();

        var launcher = new LinuxGameProcessLauncher(
            platform,
            deployment,
            starter,
            new FakeEnvironmentProvider(new Dictionary<string, string> { ["LD_PRELOAD"] = PreloadPath }));
        CreateInstalledLinuxGameIn(game);

        launcher.TryStart(ExecutablePath(game), game, out _);

        Assert.Equal(PreloadPath, starter.LastStartInfo!.Environment["LD_PRELOAD"]);
    }

    private static void CreateInstalledLinuxGameIn(string game)
    {
        File.WriteAllText(Path.Combine(game, "DustAET"), string.Empty);
        var asher = Path.Combine(game, "Asher");
        Directory.CreateDirectory(asher);
        File.WriteAllText(Path.Combine(asher, "libasher_bootstrap.so"), "bootstrap");
        File.WriteAllText(Path.Combine(asher, "Asher.Runtime.dll"), "runtime");
        File.WriteAllText(Path.Combine(asher, "Asher.SDK.dll"), "sdk");
        File.WriteAllText(Path.Combine(asher, "0Harmony.dll"), "harmony");
        File.WriteAllText(Path.Combine(asher, "THIRD-PARTY-NOTICES.md"), "notices");
        File.WriteAllText(Path.Combine(asher, LinuxRuntimeDeployment.ManifestFileName), "{\"schemaVersion\":1}");
    }

    [Fact]
    public void SetsAsherEnvironmentVariables()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(temp);

        launcher.TryStart(ExecutablePath(game), game, out _);
        var environment = starter.LastStartInfo!.Environment;

        Assert.Equal(AsherPaths.GetRuntimeFolderPath(game), environment["ASHER_HOME"]);
        Assert.Equal(AsherPaths.GetModsFolderPath(game), environment["ASHER_MODS_PATH"]);
        Assert.Equal(AsherPaths.GetLogsFolderPath(game), environment["ASHER_LOG_PATH"]);
        Assert.Equal("default", environment["ASHER_PROFILE"]);
        Assert.Equal(AsherPaths.GetRuntimeFolderPath(game), environment["MONO_PATH"]);
    }

    [Fact]
    public void PreservesExistingAsherProfile()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(
            temp,
            new Dictionary<string, string> { ["ASHER_PROFILE"] = "modpack" });

        launcher.TryStart(ExecutablePath(game), game, out _);

        Assert.Equal("modpack", starter.LastStartInfo!.Environment["ASHER_PROFILE"]);
    }

    [Fact]
    public void PrependsExistingMonoPath()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(
            temp,
            new Dictionary<string, string> { ["MONO_PATH"] = "/opt/mono" });

        launcher.TryStart(ExecutablePath(game), game, out _);

        Assert.Equal(
            AsherPaths.GetRuntimeFolderPath(game) + ":/opt/mono",
            starter.LastStartInfo!.Environment["MONO_PATH"]);
    }

    [Fact]
    public void PreservesUnrelatedInheritedVariables()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(
            temp,
            new Dictionary<string, string>
            {
                ["PATH"] = "/usr/bin",
                ["SOME_PARENT_VAR"] = "keep-me"
            });

        launcher.TryStart(ExecutablePath(game), game, out _);
        var environment = starter.LastStartInfo!.Environment;

        Assert.Equal("/usr/bin", environment["PATH"]);
        Assert.Equal("keep-me", environment["SOME_PARENT_VAR"]);
    }

    [Fact]
    public void RejectsIncompleteInstallation()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        temp.WriteFile(Path.Combine("game", "Asher", "libasher_bootstrap.so"), "bootstrap");

        var platform = new LinuxPlatformInfo();
        var starter = new FakeProcessStarter();
        var launcher = new LinuxGameProcessLauncher(
            platform,
            new LinuxRuntimeDeployment(platform),
            starter,
            new FakeEnvironmentProvider());

        Assert.False(launcher.TryStart(ExecutablePath(game), game, out var error));
        Assert.NotNull(error);
        Assert.Contains("incompleta", error);
        Assert.Null(starter.LastStartInfo);
    }

    [Fact]
    public void RejectsMissingBootstrap()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(temp);
        File.Delete(BootstrapPath(game));

        Assert.False(launcher.TryStart(ExecutablePath(game), game, out var error));
        Assert.NotNull(error);
        Assert.Contains("Bootstrap", error);
        Assert.Null(starter.LastStartInfo);
    }

    [Fact]
    public void ReturnsFalseWhenStartThrows()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(temp);
        starter.Failure = new InvalidOperationException("boom");

        Assert.False(launcher.TryStart(ExecutablePath(game), game, out var error));
        Assert.NotNull(error);
        Assert.Contains("boom", error);
    }

    [Fact]
    public void WindowsLaunchesSupervisedWithLaunchId()
    {
        using var temp = new TempDirectory();
        var starter = new FakeProcessStarter();
        var launcher = new WindowsGameProcessLauncher(starter, 0);
        var game = temp.CreateDirectory("game");
        var executable = Path.Combine(game, "DustAET.exe");

        Assert.True(launcher.TryStart(executable, game, out var error));
        Assert.Null(error);
        Assert.NotNull(starter.LastStartInfo);
        Assert.Equal(executable, starter.LastStartInfo!.FileName);
        Assert.Equal(game, starter.LastStartInfo.WorkingDirectory);
        Assert.False(starter.LastStartInfo.UseShellExecute);
        Assert.False(starter.LastStartInfo.RedirectStandardOutput);
        Assert.False(starter.LastStartInfo.RedirectStandardError);
        Assert.False(string.IsNullOrWhiteSpace(starter.LastStartInfo.Environment["ASHER_LAUNCH_ID"]));
    }

    [Fact]
    public void WindowsReportsFatalStatusForTheSameLaunch()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var executable = Path.Combine(game, "DustAET.exe");
        File.WriteAllBytes(executable, new byte[] { (byte)'M', (byte)'Z' });
        var starter = new StatusWritingStarter();
        var launcher = new WindowsGameProcessLauncher(starter, 2000);

        Assert.False(launcher.TryStart(executable, game, out var error));
        Assert.NotNull(error);
        Assert.Contains("runtime", error);
        Assert.Contains("boom", error);
    }

    private sealed class StatusWritingStarter : IProcessStarter
    {
        public void Start(ProcessStartInfo startInfo)
        {
            var launchId = startInfo.Environment["ASHER_LAUNCH_ID"] ?? string.Empty;
            var logs = Path.Combine(startInfo.WorkingDirectory, "Asher", "AsherLogs");
            Directory.CreateDirectory(logs);
            var message = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("boom"));
            File.WriteAllText(
                Path.Combine(logs, "launch-status.txt"),
                $"launchId={launchId}\nstage=fatal\nfailureStage=runtime\nerrorCode=launcher_missing_file\nmessageB64={message}\n");
        }
    }

    [Fact]
    public void WindowsPreservesLauncherErrorCodeParamsAndDetails()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var executable = Path.Combine(game, "DustAET.exe");
        File.WriteAllBytes(executable, new byte[] { (byte)'M', (byte)'Z' });
        var starter = new StatusWritingStarter();
        var launcher = new WindowsGameProcessLauncher(starter, 2000);

        Assert.False(launcher.TryStartDetailed(executable, game, out var error));
        Assert.NotNull(error);
        Assert.Equal("launcher_missing_file", error!.Code);
        Assert.Equal("runtime", error.Params!["stage"]);
        Assert.Equal("boom", error.Params["detail"]);
    }

    [Fact]
    public void LinuxReportsStructuredBootstrapError()
    {
        using var temp = new TempDirectory();
        var (launcher, starter, game) = CreateLinuxLauncher(temp);
        File.Delete(BootstrapPath(game));

        Assert.False(launcher.TryStartDetailed(ExecutablePath(game), game, out var error));
        Assert.NotNull(error);
        Assert.Equal("bootstrap_missing", error!.Code);
        Assert.Equal(BootstrapPath(game), error.Params!["path"]);
        Assert.Null(starter.LastStartInfo);
    }

    [Fact]
    public void WindowsAcceptsLegacyLauncherWithoutStatusProtocol()
    {
        using var temp = new TempDirectory();
        var starter = new FakeProcessStarter();
        var launcher = new WindowsGameProcessLauncher(starter, 100);
        var game = temp.CreateDirectory("game");
        var executable = Path.Combine(game, "DustAET.exe");
        File.WriteAllBytes(executable, new byte[] { (byte)'M', (byte)'Z' });

        Assert.True(launcher.TryStartDetailed(executable, game, out var error));
        Assert.Null(error);
        Assert.NotNull(starter.LastStartInfo);
    }

    [Fact]
    public void WindowsReturnsFalseWhenStartThrows()
    {
        using var temp = new TempDirectory();
        var starter = new FakeProcessStarter { Failure = new InvalidOperationException("boom") };
        var launcher = new WindowsGameProcessLauncher(starter);
        var game = temp.CreateDirectory("game");

        Assert.False(launcher.TryStart(Path.Combine(game, "DustAET.exe"), game, out var error));
        Assert.NotNull(error);
        Assert.Contains("boom", error);
    }
}
