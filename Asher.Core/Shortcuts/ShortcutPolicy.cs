using System.Text.RegularExpressions;

namespace Asher.Core.Shortcuts
{
    /// <summary>
    /// Single validation policy for keyboard shortcuts persisted by Asher. The Fullscreen Switch
    /// mod parses the canonical form (Ctrl/Alt/Shift + one key), so unsupported or reserved
    /// combinations are rejected here instead of silently failing in game.
    /// </summary>
    public static class ShortcutPolicy
    {
        public const string DefaultShortcut = "Alt+Enter";

        private static readonly HashSet<string> AllowedKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "Enter", "Space", "Tab", "Backspace", "Delete", "Insert",
            "Home", "End", "PageUp", "PageDown", "Up", "Down", "Left", "Right"
        };

        private static readonly HashSet<string> ReservedKeys = new(StringComparer.OrdinalIgnoreCase)
        {
            "Escape", "PrintScreen"
        };

        private static readonly Regex LetterKey = new("^[A-Z]$", RegexOptions.Compiled);
        private static readonly Regex DigitKey = new("^[0-9]$", RegexOptions.Compiled);
        private static readonly Regex FunctionKey = new("^F([1-9]|1[0-9]|2[0-4])$", RegexOptions.Compiled);

        public static ShortcutValidationResult Validate(
            string? shortcut,
            IEnumerable<string>? otherShortcuts = null)
        {
            if (string.IsNullOrWhiteSpace(shortcut))
                return Invalid("empty", "Enter a key combination.");

            var modifiers = new HashSet<string>(StringComparer.Ordinal);
            string? mainKey = null;
            var hasWindowsKey = false;

            foreach (var rawToken in shortcut.Split('+'))
            {
                var token = rawToken.Trim();
                if (token.Length == 0)
                    continue;

                var modifier = NormalizeModifier(token);
                if (modifier == "Win")
                {
                    hasWindowsKey = true;
                    continue;
                }

                if (modifier != null)
                {
                    modifiers.Add(modifier);
                    continue;
                }

                if (mainKey != null)
                    return Invalid("multiple_keys", "Use only one non-modifier key.");

                mainKey = NormalizeKey(token);
                if (mainKey == null)
                    return Invalid("unsupported_key", $"'{token}' is not a supported key.");
            }

            if (hasWindowsKey)
                return Invalid("win_key", "Windows key combinations are reserved by the system.");

            if (mainKey == null)
                return Invalid("modifier_only", "The shortcut needs a key besides Ctrl, Alt or Shift.");

            if (ReservedKeys.Contains(mainKey))
                return Invalid("reserved", $"{mainKey} is reserved by Asher or the system.");

            if (!IsAllowedKey(mainKey))
                return Invalid("unsupported_key", $"{mainKey} is not a supported key.");

            if (IsReservedCombination(mainKey, modifiers))
                return Invalid("reserved", $"{Format(mainKey, modifiers)} is reserved by Windows.");

            var normalized = Format(mainKey, modifiers);

            if (otherShortcuts != null)
            {
                foreach (var other in otherShortcuts)
                {
                    var otherResult = Validate(other);
                    if (otherResult.IsValid
                        && string.Equals(otherResult.Normalized, normalized, StringComparison.OrdinalIgnoreCase))
                    {
                        return Invalid("conflict", $"{normalized} is already used by another Asher shortcut.");
                    }
                }
            }

            return new ShortcutValidationResult
            {
                IsValid = true,
                Normalized = normalized
            };
        }

        private static string? NormalizeModifier(string token) =>
            token.ToLowerInvariant() switch
            {
                "ctrl" or "control" => "Ctrl",
                "alt" => "Alt",
                "shift" => "Shift",
                "win" or "windows" or "meta" => "Win",
                _ => null
            };

        private static string? NormalizeKey(string token)
        {
            if (token.Equals("esc", StringComparison.OrdinalIgnoreCase))
                return "Escape";
            if (token.Equals("del", StringComparison.OrdinalIgnoreCase))
                return "Delete";
            if (token.Equals("return", StringComparison.OrdinalIgnoreCase))
                return "Enter";
            if (token.Equals("escape", StringComparison.OrdinalIgnoreCase))
                return "Escape";
            if (token.Equals("printscreen", StringComparison.OrdinalIgnoreCase))
                return "PrintScreen";

            var upper = token.ToUpperInvariant();
            if (LetterKey.IsMatch(upper) || DigitKey.IsMatch(token) || FunctionKey.IsMatch(upper))
                return upper;

            return AllowedKeys.FirstOrDefault(key => key.Equals(token, StringComparison.OrdinalIgnoreCase));
        }

        private static bool IsAllowedKey(string key) =>
            LetterKey.IsMatch(key)
            || DigitKey.IsMatch(key)
            || FunctionKey.IsMatch(key)
            || AllowedKeys.Contains(key);

        private static bool IsReservedCombination(string mainKey, HashSet<string> modifiers)
        {
            var alt = modifiers.Contains("Alt");
            var ctrl = modifiers.Contains("Ctrl");

            return mainKey switch
            {
                "F4" => alt,
                "Delete" => ctrl && alt,
                "Tab" => alt,
                "Escape" => alt || ctrl,
                "Space" => alt,
                _ => false
            };
        }

        private static string Format(string mainKey, HashSet<string> modifiers)
        {
            var parts = new List<string>(4);
            if (modifiers.Contains("Ctrl"))
                parts.Add("Ctrl");
            if (modifiers.Contains("Alt"))
                parts.Add("Alt");
            if (modifiers.Contains("Shift"))
                parts.Add("Shift");
            parts.Add(mainKey);
            return string.Join("+", parts);
        }

        private static ShortcutValidationResult Invalid(string code, string reason) =>
            new()
            {
                IsValid = false,
                Code = code,
                Reason = reason
            };
    }

    public sealed class ShortcutValidationResult
    {
        public bool IsValid { get; set; }
        public string Normalized { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public string Reason { get; set; } = string.Empty;
    }
}
