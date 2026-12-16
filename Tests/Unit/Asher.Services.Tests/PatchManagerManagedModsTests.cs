using Asher.Services.Implementations;
using Asher.Services.Interfaces;

namespace Asher.Services.Tests;

public class PatchManagerManagedModsTests
{
    private const string RichPresenceFile = "Asher.Patching.RichPresence.dll";
    private const string SessionStateFile = "Asher.Patching.SessionState.dll";
    private const string FullscreenFile = "Asher.Patching.FullscreenSwitch.dll";
    private const string SwitchLangFile = "Asher.Patching.SwitchLang.dll";

    private sealed class StubLaunch : IGameLaunchService
    {
        public string? GameFolder { get; set; }
        public string? ResolveGameFolderPath() => GameFolder;
        public bool TryLaunchGame(out string? errorMessage)
        {
            errorMessage = null;
            return true;
        }
    }

    private static (PatchManagerService Service, StubLaunch Launch, string Game) Create(string gameRoot)
    {
        var launch = new StubLaunch { GameFolder = gameRoot };
        var validator = new Func<string, ModuleValidationResult>(_ => new ModuleValidationResult
        {
            IsValid = true,
            State = "valid"
        });
        return (new PatchManagerService(launch, validator), launch, gameRoot);
    }

    private static string ModsFile(string game, string fileName) =>
        Path.Combine(game, "Asher", "Mods", fileName);

    private static string DisabledFile(string game, string fileName) =>
        Path.Combine(game, "Asher", "Mods", "disabled", fileName);

    [Fact]
    public async Task FullscreenPatchIsListedAndCanBeToggled()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        Directory.CreateDirectory(Path.Combine(game, "Asher", "Mods", "disabled"));
        File.WriteAllBytes(DisabledFile(game, FullscreenFile), new byte[] { (byte)'M', (byte)'Z' });
        var (service, _, _) = Create(game);

        var mods = await service.GetModsAsync();
        Assert.Contains(mods, mod => mod.FileName == FullscreenFile && !mod.IsEnabled);
        Assert.True(File.Exists(DisabledFile(game, FullscreenFile)));

        Assert.True(await service.SetModEnabledAsync(FullscreenFile, true));
        Assert.True(File.Exists(ModsFile(game, FullscreenFile)));
        Assert.True(await service.SetModEnabledAsync(FullscreenFile, false));
        Assert.True(File.Exists(DisabledFile(game, FullscreenFile)));
    }

    [Fact]
    public async Task SwitchLanguagePatchIsListedAndCanBeToggled()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        Directory.CreateDirectory(Path.Combine(game, "Asher", "Mods", "disabled"));
        File.WriteAllBytes(DisabledFile(game, SwitchLangFile), new byte[] { (byte)'M', (byte)'Z' });
        var (service, _, _) = Create(game);

        var mods = await service.GetModsAsync();
        Assert.Contains(mods, mod => mod.FileName == SwitchLangFile && !mod.IsEnabled);
        Assert.True(File.Exists(DisabledFile(game, SwitchLangFile)));

        Assert.True(await service.SetModEnabledAsync(SwitchLangFile, true));
        Assert.True(File.Exists(ModsFile(game, SwitchLangFile)));
        Assert.True(await service.SetModEnabledAsync(SwitchLangFile, false));
        Assert.True(File.Exists(DisabledFile(game, SwitchLangFile)));
    }

    [Fact]
    public async Task DuplicateDisabledCopyIsRemovedWhenEnabledCopyExists()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        Directory.CreateDirectory(Path.Combine(game, "Asher", "Mods", "disabled"));
        File.WriteAllBytes(ModsFile(game, FullscreenFile), new byte[] { (byte)'M', (byte)'Z' });
        File.WriteAllBytes(DisabledFile(game, FullscreenFile), new byte[] { (byte)'M', (byte)'Z' });
        var (service, _, _) = Create(game);

        var mods = await service.GetModsAsync();

        var item = Assert.Single(mods, mod => mod.FileName == FullscreenFile);
        Assert.True(item.IsEnabled);
        Assert.False(File.Exists(DisabledFile(game, FullscreenFile)));
    }

    [Fact]
    public async Task RichPresenceKeepsSessionStateEnabledAndHiddenAsDependency()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        Directory.CreateDirectory(Path.Combine(game, "Asher", "Mods", "disabled"));
        File.WriteAllBytes(ModsFile(game, RichPresenceFile), new byte[] { (byte)'M', (byte)'Z' });
        File.WriteAllBytes(DisabledFile(game, SessionStateFile), new byte[] { (byte)'M', (byte)'Z' });
        var (service, _, _) = Create(game);

        var mods = await service.GetModsAsync();

        Assert.True(File.Exists(ModsFile(game, SessionStateFile)));
        Assert.False(File.Exists(DisabledFile(game, SessionStateFile)));
        Assert.DoesNotContain(mods, mod => mod.FileName == SessionStateFile);
        Assert.False(await service.SetModEnabledAsync(SessionStateFile, false));

        Assert.True(await service.SetModEnabledAsync(RichPresenceFile, false));
        Assert.True(File.Exists(DisabledFile(game, SessionStateFile)));
        Assert.False(File.Exists(ModsFile(game, SessionStateFile)));
    }
}
