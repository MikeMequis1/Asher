using System.Text.Json;
using Asher.Patching.RichPresence;

namespace Asher.Services.Tests;

public sealed class PresenceConfigTests
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static PresenceConfigLoadResult LoadJson(string json) =>
        PresenceConfig.Parse(
            json,
            text => JsonSerializer.Deserialize<PresenceConfig.GameplayConfig>(text, JsonOptions));

    [Fact]
    public void Missing_file_returns_defaults()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");

        var result = PresenceConfig.Load(
            game,
            _ => throw new InvalidOperationException("deserializer must not run"));

        Assert.True(result.Success);
        Assert.True(result.Config.Enabled);
        Assert.Equal("en-US", result.Config.Language);
        Assert.True(result.Config.ShowRegion);
        Assert.True(result.Config.ShowLevel);
        Assert.False(result.Config.ShowProgress);
        Assert.False(result.Config.ShowGold);
        Assert.False(result.Config.ShowQuests);
        Assert.True(result.Config.ShowTimer);
    }

    [Fact]
    public void Valid_json_maps_all_fields()
    {
        using var temp = new TempDirectory();
        var game = temp.CreateGameFolder("game");
        var configPath = Path.Combine(game, "Asher", "Mods", "config", "gameplay.json");
        Directory.CreateDirectory(Path.GetDirectoryName(configPath)!);
        File.WriteAllText(configPath, """
        {
          "RichPresenceEnabled": false,
          "UiLanguage": "pt-BR",
          "RichPresenceShowRegion": false,
          "RichPresenceShowLevel": true,
          "RichPresenceShowProgress": true,
          "RichPresenceShowGold": true,
          "RichPresenceShowQuests": true,
          "RichPresenceShowTimer": false
        }
        """);

        var result = PresenceConfig.Load(
            game,
            text => JsonSerializer.Deserialize<PresenceConfig.GameplayConfig>(text, JsonOptions));

        Assert.True(result.Success);
        Assert.False(result.Config.Enabled);
        Assert.Equal("pt-BR", result.Config.Language);
        Assert.False(result.Config.ShowRegion);
        Assert.True(result.Config.ShowLevel);
        Assert.True(result.Config.ShowProgress);
        Assert.True(result.Config.ShowGold);
        Assert.True(result.Config.ShowQuests);
        Assert.False(result.Config.ShowTimer);
    }

    [Fact]
    public void Missing_fields_use_defaults()
    {
        var result = LoadJson("{}");

        Assert.True(result.Success);
        Assert.True(result.Config.Enabled);
        Assert.Equal("en-US", result.Config.Language);
        Assert.True(result.Config.ShowRegion);
        Assert.True(result.Config.ShowLevel);
        Assert.False(result.Config.ShowProgress);
        Assert.True(result.Config.ShowTimer);
    }

    [Fact]
    public void Null_deserialization_is_a_failure()
    {
        var result = LoadJson("null");

        Assert.False(result.Success);
        Assert.Contains("empty", result.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deserializer_exception_is_a_failure()
    {
        var result = PresenceConfig.Parse("{", _ => throw new JsonException("bad json"));

        Assert.False(result.Success);
        Assert.Contains("bad json", result.Error);
    }

    [Fact]
    public void ToOptions_maps_flags()
    {
        var result = LoadJson("""
        {
          "RichPresenceShowRegion": false,
          "RichPresenceShowLevel": false,
          "RichPresenceShowProgress": true,
          "RichPresenceShowGold": true,
          "RichPresenceShowQuests": true,
          "RichPresenceShowTimer": false
        }
        """);

        var options = result.Config.ToOptions();
        Assert.False(options.ShowRegion);
        Assert.False(options.ShowLevel);
        Assert.True(options.ShowProgress);
        Assert.True(options.ShowGold);
        Assert.True(options.ShowQuests);
        Assert.False(options.ShowTimer);
    }
}
