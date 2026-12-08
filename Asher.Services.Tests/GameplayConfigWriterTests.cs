using Asher.Core;
using Asher.Services.Implementations;

namespace Asher.Services.Tests;

public sealed class GameplayConfigWriterTests
{
    [Fact]
    public void Write_CreatesConfigWithCurrentValues()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");

        GameplayConfigWriter.Write(game, new AsherSettings
        {
            GameLanguage = "de",
            GameLanguageEnabled = true,
            FullscreenShortcut = "Ctrl+F11",
            FullscreenShortcutEnabled = true
        });

        var json = File.ReadAllText(GameplayConfigWriter.GetConfigPath(game));
        Assert.Contains("\"Language\": \"de\"", json);
        Assert.Contains("\"LanguageEnabled\": true", json);
        Assert.Contains("\"FullscreenShortcut\": \"Ctrl+F11\"", json);
        Assert.Contains("\"FullscreenShortcutEnabled\": true", json);
    }

    [Fact]
    public void Write_FallsBackToDefaultShortcutAndIgnoresMissingFolder()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");

        GameplayConfigWriter.Write(game, new AsherSettings { FullscreenShortcut = " " });
        Assert.Contains(
            $"\"FullscreenShortcut\": \"{GameplayConfigWriter.DefaultFullscreenShortcut}\"",
            File.ReadAllText(GameplayConfigWriter.GetConfigPath(game)));

        GameplayConfigWriter.Write(Path.Combine(game, "missing"), new AsherSettings());
        Assert.False(File.Exists(GameplayConfigWriter.GetConfigPath(Path.Combine(game, "missing"))));
    }
}
