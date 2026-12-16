using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Services.Implementations;
using Asher.Services.Installations;
using Asher.Services.Interfaces;

namespace Asher.Services.Tests;

public sealed class SettingsConsistencyTests
{
    private static string CreateAsherInstalledGame(TempDirectory temp, string relative)
    {
        var game = temp.CreateDirectory(relative);
        temp.WriteFile(Path.Combine(relative, "DustAET.exe"), "launcher");
        temp.WriteFile(Path.Combine(relative, "DustAET"), "launcher");
        temp.WriteFile(Path.Combine(relative, "DustAET.real.exe"), "real");
        temp.WriteFile(Path.Combine(relative, "Asher", "Asher.Runtime.dll"), "runtime");
        temp.WriteFile(Path.Combine(relative, "Asher", "libasher_bootstrap.so"), "bootstrap");
        return game;
    }

    [Fact]
    public void GameplayPreferencesMirrorToEveryInstalledRegistrationWithoutTouchingOtherFiles()
    {
        using var temp = new TempDirectory();
        AsherPaths.SetConfigDirectoryOverride(temp.Root);
        try
        {
            var first = CreateAsherInstalledGame(temp, "first");
            var second = CreateAsherInstalledGame(temp, "second");
            var vanilla = temp.CreateDirectory("vanilla");
            temp.WriteFile(Path.Combine("vanilla", "DustAET.exe"), "vanilla");
            var firstContent = temp.WriteFile(Path.Combine("first", "Asher", "patches", "content.json"), "{\"first\":true}");
            var secondContent = temp.WriteFile(Path.Combine("second", "Asher", "patches", "content.json"), "{\"second\":true}");

            var settings = new AsherSettings
            {
                Installations =
                {
                    new GameInstallation { Id = "first", Path = first, Distribution = "GOG" },
                    new GameInstallation { Id = "second", Path = second, Distribution = "Steam" },
                    new GameInstallation { Id = "vanilla", Path = vanilla, Distribution = "GOG" }
                },
                ActiveInstallationId = "first",
                GameFolderPath = first,
                GameLanguage = "pt-BR",
                GameLanguageEnabled = true,
                FullscreenShortcut = "Ctrl+Shift+F",
                FullscreenShortcutEnabled = true
            };
            var service = new SettingsService();
            service.Save(settings, writeGameplayConfig: true);

            var firstJson = File.ReadAllText(GameplayConfigWriter.GetConfigPath(first));
            var secondJson = File.ReadAllText(GameplayConfigWriter.GetConfigPath(second));
            Assert.Contains("\"Language\": \"pt-BR\"", firstJson);
            Assert.Contains("\"Language\": \"pt-BR\"", secondJson);
            Assert.Contains("\"FullscreenShortcut\": \"Ctrl+Shift+F\"", firstJson);
            Assert.Contains("\"FullscreenShortcut\": \"Ctrl+Shift+F\"", secondJson);
            Assert.False(File.Exists(GameplayConfigWriter.GetConfigPath(vanilla)));
            Assert.Equal("{\"first\":true}", File.ReadAllText(firstContent));
            Assert.Equal("{\"second\":true}", File.ReadAllText(secondContent));

            settings.GameLanguage = "de";
            settings.FullscreenShortcut = "Alt+F11";
            service.Save(settings, writeGameplayConfig: true);

            Assert.Contains("\"Language\": \"de\"", File.ReadAllText(GameplayConfigWriter.GetConfigPath(first)));
            Assert.Contains("\"Language\": \"de\"", File.ReadAllText(GameplayConfigWriter.GetConfigPath(second)));
            Assert.Contains("\"FullscreenShortcut\": \"Alt+F11\"", File.ReadAllText(GameplayConfigWriter.GetConfigPath(first)));
            Assert.Contains("\"FullscreenShortcut\": \"Alt+F11\"", File.ReadAllText(GameplayConfigWriter.GetConfigPath(second)));
        }
        finally
        {
            AsherPaths.SetConfigDirectoryOverride(null);
        }
    }

    [Fact]
    public void ActivationSynchronizesGameplayConfigToTheSelectedInstalledFolder()
    {
        using var temp = new TempDirectory();
        AsherPaths.SetConfigDirectoryOverride(temp.Root);
        try
        {
            var first = CreateAsherInstalledGame(temp, "first");
            var second = CreateAsherInstalledGame(temp, "second");
            var platform = new WindowsPlatformInfo();
            var settingsService = new SettingsService();
            var settings = new AsherSettings
            {
                Installations =
                {
                    new GameInstallation { Id = "first", Path = first, Distribution = "GOG" },
                    new GameInstallation { Id = "second", Path = second, Distribution = "GOG" }
                },
                ActiveInstallationId = "first",
                GameFolderPath = first,
                GameLanguage = "ja",
                GameLanguageEnabled = true
            };
            settingsService.Save(settings, writeGameplayConfig: false);
            var gameFolders = new GameFolderService(new EmptyDiscovery());
            var installation = new GameInstallationService(
                new Asher.Services.Platform.WindowsGameExecutableLayout(),
                new Asher.Services.Platform.WindowsRuntimeDeployment(),
                platform);
            var catalog = new InstallationCatalogService(
                settingsService,
                gameFolders,
                installation,
                platform,
                new OperationGate());

            Assert.True(catalog.SetActiveInstallation("second").Success);

            Assert.True(File.Exists(GameplayConfigWriter.GetConfigPath(second)));
            Assert.Contains("\"Language\": \"ja\"", File.ReadAllText(GameplayConfigWriter.GetConfigPath(second)));
        }
        finally
        {
            AsherPaths.SetConfigDirectoryOverride(null);
        }
    }

    private sealed class EmptyDiscovery : IGameFolderDiscovery
    {
        public IEnumerable<GameFolderCandidate> EnumerateGameFolderCandidates() =>
            Array.Empty<GameFolderCandidate>();
    }
}
