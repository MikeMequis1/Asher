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
        Assert.Contains("\"RichPresenceEnabled\": true", json);
        Assert.Contains("\"UiLanguage\": \"en-US\"", json);
    }

    [Fact]
    public void Write_PersistsRichPresenceToggle()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");

        GameplayConfigWriter.Write(game, new AsherSettings { RichPresenceEnabled = false });

        Assert.Contains(
            "\"RichPresenceEnabled\": false",
            File.ReadAllText(GameplayConfigWriter.GetConfigPath(game)));
    }

    [Fact]
    public void Write_PersistsRichPresenceOptions()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");

        GameplayConfigWriter.Write(game, new AsherSettings
        {
            RichPresencePreset = "custom",
            RichPresenceShowRegion = false,
            RichPresenceShowLevel = true,
            RichPresenceShowProgress = true,
            RichPresenceShowGold = true,
            RichPresenceShowQuests = true,
            RichPresenceShowTimer = false
        });

        var json = File.ReadAllText(GameplayConfigWriter.GetConfigPath(game));
        Assert.Contains("\"RichPresencePreset\": \"custom\"", json);
        Assert.Contains("\"RichPresenceShowRegion\": false", json);
        Assert.Contains("\"RichPresenceShowLevel\": true", json);
        Assert.Contains("\"RichPresenceShowProgress\": true", json);
        Assert.Contains("\"RichPresenceShowGold\": true", json);
        Assert.Contains("\"RichPresenceShowQuests\": true", json);
        Assert.Contains("\"RichPresenceShowTimer\": false", json);
    }

    [Fact]
    public void Write_keeps_installations_independent()
    {
        using var temp = new TempDirectory();
        var first = temp.CreateGameFolder("first");
        var second = temp.CreateGameFolder("second");

        GameplayConfigWriter.Write(first, new AsherSettings
        {
            GameLanguage = "de",
            GameLanguageEnabled = true,
            FullscreenShortcut = "Ctrl+F11"
        });
        GameplayConfigWriter.Write(second, new AsherSettings
        {
            GameLanguage = "ja",
            GameLanguageEnabled = false,
            FullscreenShortcut = "Alt+F12"
        });

        var firstJson = File.ReadAllText(GameplayConfigWriter.GetConfigPath(first));
        var secondJson = File.ReadAllText(GameplayConfigWriter.GetConfigPath(second));

        Assert.Contains("\"Language\": \"de\"", firstJson);
        Assert.Contains("\"Language\": \"ja\"", secondJson);
        Assert.Contains("\"FullscreenShortcut\": \"Ctrl+F11\"", firstJson);
        Assert.Contains("\"FullscreenShortcut\": \"Alt+F12\"", secondJson);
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
