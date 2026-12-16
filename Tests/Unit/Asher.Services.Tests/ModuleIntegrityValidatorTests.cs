using Asher.Services.Implementations;
using Asher.Services.Interfaces;

namespace Asher.Services.Tests;

public class ModuleIntegrityValidatorTests
{
    private sealed class StubLaunch : IGameLaunchService
    {
        public StubLaunch(string folder) => GameFolder = folder;
        public string GameFolder { get; set; }
        public string? ResolveGameFolderPath() => GameFolder;
        public bool TryLaunchGame(out string? errorMessage)
        {
            errorMessage = null;
            return true;
        }
    }

    [Fact]
    public void MissingFileIsReportedAsMissing()
    {
        using var temp = new TempDirectory();
        var path = Path.Combine(temp.Root, "Asher.Patching.MusicReplacer.dll");

        var result = ModuleIntegrityValidator.Validate(path);

        Assert.False(result.IsValid);
        Assert.Equal("missing", result.State);
        Assert.Equal("file_missing", result.ReasonCode);
    }

    [Fact]
    public void TextRenamedAsDllIsInvalid()
    {
        using var temp = new TempDirectory();
        var path = temp.WriteFile("Asher.Patching.MusicReplacer.dll", "not a PE assembly");

        var result = ModuleIntegrityValidator.Validate(path);

        Assert.False(result.IsValid);
        Assert.Equal("invalid", result.State);
    }

    [Fact]
    public void EmptyDllIsInvalid()
    {
        using var temp = new TempDirectory();
        var path = temp.WriteFile("Asher.Patching.MusicReplacer.dll", string.Empty);

        var result = ModuleIntegrityValidator.Validate(path);

        Assert.False(result.IsValid);
        Assert.Equal("empty_file", result.ReasonCode);
    }

    [Fact]
    public void WrongAssemblyNameIsRejectedEvenWhenFileNameMatches()
    {
        using var temp = new TempDirectory();
        var path = temp.WriteFile("Asher.Patching.MusicReplacer.dll", "MZ" + new string('\0', 128));

        var spec = new ModuleIdentitySpec
        {
            ModuleId = "music-replacer",
            FileName = "Asher.Patching.MusicReplacer.dll",
            AssemblyName = "Expected.Assembly"
        };
        var result = ModuleIntegrityValidator.Validate(path, spec);

        Assert.False(result.IsValid);
        Assert.NotEqual("valid", result.State);
    }

    [Fact]
    public void CatalogCoversAllShippedModules()
    {
        var expected = new[]
        {
            "Asher.Patching.MusicReplacer.dll",
            "Asher.Patching.ContentPatcher.dll",
            "Asher.Patching.DebugEnabler.dll",
            "Asher.Patching.DisableAirSeek.dll",
            "Asher.Patching.DisableDropDespawn.dll",
            "Asher.Patching.FullscreenSwitch.dll",
            "Asher.Patching.GraphicsDeprofiler.dll",
            "Asher.Patching.IntroSkipper.dll",
            "Asher.Patching.MuteVoiceActing.dll",
            "Asher.Patching.OverheatDisabler.dll",
            "Asher.Patching.PrevStateFix.dll",
            "Asher.Patching.RichPresence.dll",
            "Asher.Patching.SessionState.dll",
            "Asher.Patching.SwitchLang.dll"
        };

        foreach (var fileName in expected)
        {
            var spec = ModuleManifestCatalog.Find(fileName);
            Assert.NotNull(spec);
            Assert.Equal(Path.GetFileNameWithoutExtension(fileName), spec!.AssemblyName);
        }
    }

    [Fact]
    public void BuiltShippedModulesPassValidation()
    {
        var root = FindRepoRoot();
        if (root == null)
            return;

        var checkedCount = 0;
        foreach (var spec in ModuleManifestCatalog.KnownModules)
        {
            var projectDir = spec.AssemblyName.Replace("Asher.Patching.", "Asher.Patching.");
            var candidate = Path.Combine(
                root, "Patches", projectDir, "bin", "x86", "Debug", spec.FileName);
            if (!File.Exists(candidate))
                continue;

            var result = ModuleIntegrityValidator.Validate(candidate, spec);
            Assert.True(result.IsValid, $"{spec.FileName}: {result.ReasonCode} {result.Reason}");
            checkedCount++;
        }

        if (checkedCount == 0)
            return;

        Assert.True(checkedCount >= 13, $"Expected built modules to be validated, found {checkedCount}.");
    }

    [Fact]
    public async Task PatchManagerMarksCorruptDllInvalidAndRefusesToggle()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateDirectory("game");
        var disabledDir = temp.CreateDirectory("game", "Asher", "Mods", "disabled");
        var fileName = "Asher.Patching.FullscreenSwitch.dll";
        var path = Path.Combine(disabledDir, fileName);
        File.WriteAllText(path, "corrupt");
        var service = new PatchManagerService(new StubLaunch(game));

        var mods = await service.GetModsAsync();

        var mod = Assert.Single(mods);
        Assert.Equal("invalid", mod.State);
        Assert.False(mod.IsEnabled);
        Assert.NotNull(mod.ReasonCode);
        Assert.False(await service.SetModEnabledAsync(fileName, true));
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(Path.Combine(game, "Asher", "Mods", fileName)));
    }

    private static string? FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Asher.sln")) ||
                Directory.Exists(Path.Combine(directory.FullName, "Patches")))
            {
                return directory.FullName;
            }
            directory = directory.Parent;
        }
        return null;
    }
}
