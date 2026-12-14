using Asher.Services.Implementations;
using Asher.Services.Interfaces;

namespace Asher.Services.Tests;

/// <summary>
/// Opt-in module installation: explicit, idempotent, never overwriting an existing file, and only
/// touching the active installation's Asher folder.
/// </summary>
public class PatchManagerOptInModuleTests
{
    private const string ContentPatcher = "content-patcher";
    private const string ContentPatcherFile = "Asher.Patching.ContentPatcher.dll";
    private const string RichPresence = "rich-presence";
    private const string RichPresenceFile = "Asher.Patching.RichPresence.dll";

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

    private sealed class StubDeployment : IRuntimeDeployment
    {
        public IReadOnlyList<string> RequiredRuntimeFiles { get; } = new[] { "Asher.Runtime.dll" };
        public IReadOnlyList<string> ManagedRuntimeFiles { get; } = new[] { "Asher.Runtime.dll" };
        public IReadOnlyList<string> DefaultModFiles { get; } = Array.Empty<string>();
        public IReadOnlyList<string> DefaultModsSourceFolderNames { get; } = new[] { "DefaultMods" };
        public bool HasActiveRuntime(string gameFolderPath) => false;
        public bool HasManagedRuntime(string gameFolderPath) => false;
        public bool IsRuntimeInstalled(string gameFolderPath) => false;
        public void DeployRuntimeFiles(string gameFolderPath, string sourceFolder) { }
        public int DeployDefaultMods(string gameFolderPath, IEnumerable<string> candidates) => 0;
        public void CleanRuntimeFiles(string gameFolderPath) { }
    }

    private static (PatchManagerService Service, StubLaunch Launch, string Game) Create(string gameRoot)
    {
        var launch = new StubLaunch { GameFolder = gameRoot };
        return (new PatchManagerService(launch, new StubDeployment()), launch, gameRoot);
    }

    private static void WritePayloadModule(string game, string fileName, bool valid = true)
    {
        var payload = Path.Combine(game, "Asher", "DefaultMods");
        Directory.CreateDirectory(payload);
        var bytes = valid ? new byte[] { (byte)'M', (byte)'Z', 0x90, 0x00 } : new byte[] { 0x00, 0x01, 0x02 };
        File.WriteAllBytes(Path.Combine(payload, fileName), bytes);
    }

    private static string ModsFile(string game, string fileName) =>
        Path.Combine(game, "Asher", "Mods", fileName);

    private static string DisabledFile(string game, string fileName) =>
        Path.Combine(game, "Asher", "Mods", "disabled", fileName);

    [Fact]
    public async Task Always_enabled_patches_are_hidden_and_moved_to_enabled()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        Directory.CreateDirectory(Path.Combine(game, "Asher", "Mods", "disabled"));
        foreach (var fileName in new[]
                 {
                     "Asher.Patching.FullscreenSwitch.dll",
                     "Asher.Patching.SwitchLang.dll"
                 })
        {
            File.WriteAllBytes(DisabledFile(game, fileName), new byte[] { (byte)'M', (byte)'Z' });
        }
        var (service, _, _) = Create(game);

        var mods = await service.GetModsAsync();

        Assert.DoesNotContain(mods, mod =>
            mod.FileName == "Asher.Patching.FullscreenSwitch.dll" ||
            mod.FileName == "Asher.Patching.SwitchLang.dll");
        Assert.True(File.Exists(ModsFile(game, "Asher.Patching.FullscreenSwitch.dll")));
        Assert.True(File.Exists(ModsFile(game, "Asher.Patching.SwitchLang.dll")));
        Assert.False(File.Exists(DisabledFile(game, "Asher.Patching.FullscreenSwitch.dll")));
        Assert.False(File.Exists(DisabledFile(game, "Asher.Patching.SwitchLang.dll")));
    }

    [Fact]
    public async Task Rich_presence_keeps_session_state_enabled_as_dependency()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        Directory.CreateDirectory(Path.Combine(game, "Asher", "Mods", "disabled"));
        File.WriteAllBytes(ModsFile(game, RichPresenceFile), new byte[] { (byte)'M', (byte)'Z' });
        File.WriteAllBytes(DisabledFile(game, "Asher.Patching.SessionState.dll"), new byte[] { (byte)'M', (byte)'Z' });
        var (service, _, _) = Create(game);

        var mods = await service.GetModsAsync();

        Assert.True(File.Exists(ModsFile(game, "Asher.Patching.SessionState.dll")));
        Assert.False(File.Exists(DisabledFile(game, "Asher.Patching.SessionState.dll")));
        Assert.Contains(mods, mod =>
            mod.FileName == "Asher.Patching.SessionState.dll" && mod.IsEnabled);
        Assert.False(await service.SetModEnabledAsync("Asher.Patching.SessionState.dll", false));
        Assert.True(File.Exists(ModsFile(game, "Asher.Patching.SessionState.dll")));
    }

    [Fact]
    public async Task Availability_reports_payload_state_without_installing()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile);
        var (service, _, _) = Create(game);

        var modules = await service.GetOptInModulesAsync();

        var content = modules.Single(module => module.Id == ContentPatcher);
        Assert.Equal("available", content.Availability);
        Assert.False(content.Installed);
        Assert.False(content.Enabled);

        var presence = modules.Single(module => module.Id == RichPresence);
        Assert.Equal("missing", presence.Availability);

        Assert.False(File.Exists(ModsFile(game, ContentPatcherFile)));
        Assert.False(File.Exists(DisabledFile(game, ContentPatcherFile)));
    }

    [Fact]
    public async Task Install_copies_the_module_as_disabled()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile);
        var (service, _, _) = Create(game);

        var result = await service.InstallOptInModuleAsync(ContentPatcher);

        Assert.True(result.Success);
        Assert.Equal("installed", result.Code);
        Assert.True(File.Exists(DisabledFile(game, ContentPatcherFile)));
        Assert.False(File.Exists(ModsFile(game, ContentPatcherFile)));

        var modules = await service.GetOptInModulesAsync();
        var content = modules.Single(module => module.Id == ContentPatcher);
        Assert.True(content.Installed);
        Assert.False(content.Enabled);
    }

    [Fact]
    public async Task Install_rich_presence_works_the_same_way()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, RichPresenceFile);
        var (service, _, _) = Create(game);

        var result = await service.InstallOptInModuleAsync(RichPresence);

        Assert.True(result.Success);
        Assert.True(File.Exists(DisabledFile(game, RichPresenceFile)));
    }

    [Fact]
    public async Task Enable_and_disable_move_the_file_without_losing_it()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile);
        var (service, _, _) = Create(game);
        await service.InstallOptInModuleAsync(ContentPatcher);

        Assert.True(await service.SetModEnabledAsync(ContentPatcherFile, true));
        Assert.True(File.Exists(ModsFile(game, ContentPatcherFile)));
        Assert.False(File.Exists(DisabledFile(game, ContentPatcherFile)));

        Assert.True(await service.SetModEnabledAsync(ContentPatcherFile, false));
        Assert.True(File.Exists(DisabledFile(game, ContentPatcherFile)));
        Assert.False(File.Exists(ModsFile(game, ContentPatcherFile)));
    }

    [Fact]
    public async Task Installing_again_is_idempotent_and_never_overwrites()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile);
        var (service, _, _) = Create(game);
        await service.InstallOptInModuleAsync(ContentPatcher);

        var first = DisabledFile(game, ContentPatcherFile);
        File.WriteAllBytes(first, new byte[] { (byte)'U', (byte)'S', (byte)'E', (byte)'R' });

        var second = await service.InstallOptInModuleAsync(ContentPatcher);

        Assert.True(second.Success);
        Assert.Equal("already_installed", second.Code);
        Assert.Equal(new byte[] { (byte)'U', (byte)'S', (byte)'E', (byte)'R' }, File.ReadAllBytes(first));
    }

    [Fact]
    public async Task Existing_enabled_copy_also_counts_as_installed()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile);
        Directory.CreateDirectory(Path.Combine(game, "Asher", "Mods"));
        File.WriteAllBytes(ModsFile(game, ContentPatcherFile), new byte[] { (byte)'M', (byte)'Z' });
        var (service, _, _) = Create(game);

        var result = await service.InstallOptInModuleAsync(ContentPatcher);

        Assert.Equal("already_installed", result.Code);
        Assert.True(File.Exists(ModsFile(game, ContentPatcherFile)));
        Assert.False(File.Exists(DisabledFile(game, ContentPatcherFile)));
    }

    [Fact]
    public async Task Unknown_or_traversal_like_ids_are_rejected()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile);
        var (service, _, _) = Create(game);

        foreach (var id in new[] { "", "unknown", "../Asher.Patching.ContentPatcher.dll", "..\\x" })
        {
            var result = await service.InstallOptInModuleAsync(id);
            Assert.False(result.Success);
            Assert.Equal("unknown_module", result.Code);
        }
    }

    [Fact]
    public async Task Missing_payload_fails_with_a_stable_code()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var (service, _, _) = Create(game);

        var result = await service.InstallOptInModuleAsync(ContentPatcher);

        Assert.False(result.Success);
        Assert.Equal("payload_missing", result.Code);
        Assert.False(File.Exists(DisabledFile(game, ContentPatcherFile)));
    }

    [Fact]
    public async Task Invalid_payload_file_fails_without_copying()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile, valid: false);
        var (service, _, _) = Create(game);

        var result = await service.InstallOptInModuleAsync(ContentPatcher);

        Assert.False(result.Success);
        Assert.Equal("payload_invalid", result.Code);
        Assert.False(File.Exists(DisabledFile(game, ContentPatcherFile)));
    }

    [Fact]
    public async Task No_active_installation_fails_cleanly()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile);
        var (service, launch, _) = Create(game);
        launch.GameFolder = null;

        var result = await service.InstallOptInModuleAsync(ContentPatcher);

        Assert.False(result.Success);
        Assert.Equal("no_active_installation", result.Code);
    }

    [Fact]
    public async Task Copy_failure_reports_and_leaves_no_temporary_file()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile);
        // Mods is a file, so the destination folder cannot be created.
        File.WriteAllText(Path.Combine(game, "Asher", "Mods"), "blocked");
        var (service, _, _) = Create(game);

        var result = await service.InstallOptInModuleAsync(ContentPatcher);

        Assert.False(result.Success);
        Assert.Equal("copy_failed", result.Code);
        var leftovers = Directory
            .GetFiles(Path.Combine(game, "Asher"), "*.tmp-*", SearchOption.AllDirectories);
        Assert.Empty(leftovers);
    }

    [Fact]
    public async Task Installing_does_not_touch_the_payload_or_other_modules()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        WritePayloadModule(game, ContentPatcherFile);
        WritePayloadModule(game, RichPresenceFile);
        var payloadFile = Path.Combine(game, "Asher", "DefaultMods", ContentPatcherFile);
        var payloadBytes = File.ReadAllBytes(payloadFile);
        var other = Path.Combine(game, "Asher", "Mods", "Existing.Mod.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(other)!);
        File.WriteAllBytes(other, new byte[] { (byte)'M', (byte)'Z' });
        var (service, _, _) = Create(game);

        await service.InstallOptInModuleAsync(ContentPatcher);

        Assert.Equal(payloadBytes, File.ReadAllBytes(payloadFile));
        Assert.Equal(new byte[] { (byte)'M', (byte)'Z' }, File.ReadAllBytes(other));
        Assert.False(File.Exists(DisabledFile(game, RichPresenceFile)));
    }
}
