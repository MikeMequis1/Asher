using Asher.Core.Shortcuts;

namespace Asher.Services.Tests;

public class ShortcutPolicyTests
{
    [Theory]
    [InlineData("Ctrl+Shift+F", "Ctrl+Shift+F")]
    [InlineData("shift + ctrl + f", "Ctrl+Shift+F")]
    [InlineData("alt+enter", "Alt+Enter")]
    [InlineData("F11", "F11")]
    [InlineData("Ctrl+1", "Ctrl+1")]
    public void Accepts_and_normalizes_valid_combinations(string input, string expected)
    {
        var result = ShortcutPolicy.Validate(input);

        Assert.True(result.IsValid);
        Assert.Equal(expected, result.Normalized);
    }

    [Theory]
    [InlineData("Alt+F4", "reserved")]
    [InlineData("Alt+Shift+F4", "reserved")]
    [InlineData("Ctrl+Alt+Delete", "reserved")]
    [InlineData("Ctrl+Alt+Shift+Delete", "reserved")]
    [InlineData("Alt+Tab", "reserved")]
    [InlineData("Alt+Shift+Tab", "reserved")]
    [InlineData("Ctrl+Escape", "reserved")]
    [InlineData("Alt+Escape", "reserved")]
    [InlineData("Ctrl+Shift+Escape", "reserved")]
    [InlineData("Alt+Space", "reserved")]
    [InlineData("Win+L", "win_key")]
    [InlineData("Ctrl+Win+F", "win_key")]
    [InlineData("Escape", "reserved")]
    [InlineData("PrintScreen", "reserved")]
    public void Rejects_reserved_combinations(string input, string code)
    {
        var result = ShortcutPolicy.Validate(input);

        Assert.False(result.IsValid);
        Assert.Equal(code, result.Code);
        Assert.False(string.IsNullOrWhiteSpace(result.Reason));
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData("   ", "empty")]
    [InlineData("Ctrl", "modifier_only")]
    [InlineData("Ctrl+Alt+Shift", "modifier_only")]
    [InlineData("Ctrl+A+B", "multiple_keys")]
    [InlineData("Ctrl+;", "unsupported_key")]
    [InlineData("Ctrl+Unknown", "unsupported_key")]
    public void Rejects_incomplete_or_unsupported_input(string input, string code)
    {
        var result = ShortcutPolicy.Validate(input);

        Assert.False(result.IsValid);
        Assert.Equal(code, result.Code);
    }

    [Fact]
    public void Rejects_a_conflict_with_another_registered_shortcut()
    {
        var result = ShortcutPolicy.Validate("Ctrl+Shift+F", new[] { "shift+ctrl+f" });

        Assert.False(result.IsValid);
        Assert.Equal("conflict", result.Code);
    }

    [Fact]
    public void Ignores_invalid_entries_in_the_conflict_list()
    {
        var result = ShortcutPolicy.Validate("Ctrl+Shift+F", new[] { "Alt+F4", "" });

        Assert.True(result.IsValid);
    }
}
