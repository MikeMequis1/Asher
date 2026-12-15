using Asher.Core;
using Asher.Services.Implementations;

namespace Asher.Services.Tests;

public sealed class GameplaySettingsDiffTests
{
    [Fact]
    public void UiLanguageAndThemeDoNotCountAsGameplayChanges()
    {
        var before = new AsherSettings { Language = "pt-BR", Theme = "Light" };
        var after = new AsherSettings { Language = "en-US", Theme = "Dark" };

        Assert.False(GameplayConfigWriter.HasGameplayChanges(before, after));
    }

    [Fact]
    public void GameLanguageShortcutAndRichPresenceDoCount()
    {
        var baseline = new AsherSettings();

        Assert.True(GameplayConfigWriter.HasGameplayChanges(
            baseline,
            new AsherSettings { GameLanguage = "pt-BR", GameLanguageEnabled = true }));

        Assert.True(GameplayConfigWriter.HasGameplayChanges(
            baseline,
            new AsherSettings { FullscreenShortcut = "Ctrl+F" }));

        Assert.True(GameplayConfigWriter.HasGameplayChanges(
            baseline,
            new AsherSettings { RichPresenceShowGold = true }));

        Assert.True(GameplayConfigWriter.HasGameplayChanges(
            baseline,
            new AsherSettings { RichPresenceEnabled = false }));
    }
}
