using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;

namespace Asher.Patching.FullscreenSwitch
{
    /// <summary>
    /// Toggles fullscreen/window with a keyboard shortcut configured in the Asher interface
    /// (default Alt+Enter). The chord is polled once per frame against the XNA/FNA keyboard state.
    /// Keys are compared by name so the check does not depend on enum type identity.
    /// </summary>
    public sealed class FullscreenSwitchPatch : BaseAsherPatchModule
    {
        private const BindingFlags InstanceFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private const BindingFlags StaticFlags =
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

        private const string ConfigFileName = "gameplay.json";
        private const string DefaultShortcut = "Alt+Enter";

        private static FieldInfo _settingsField;
        private static PropertyInfo _settingsFullScreenProperty;
        private static FieldInfo _graphicsField;
        private static PropertyInfo _graphicsIsFullScreenProperty;
        private static MethodInfo _graphicsApplyChangesMethod;

        private static MethodInfo _keyboardGetStateMethod;
        private static MethodInfo _keyboardGetPressedKeysMethod;

        private static List<HashSet<string>> _requiredModifierGroups = new List<HashSet<string>>();
        private static string _mainKeyName;
        private static bool _chordWasDown;

        public static bool Enabled { get; set; }

        public override void Apply(Harmony harmony)
        {
            if (!Enabled)
            {
                AsherLog.Info("[FullscreenSwitch] Patch desabilitado por configuracao");
                return;
            }

            try
            {
                var config = LoadConfig();
                if (!config.FullscreenShortcutEnabled)
                {
                    AsherLog.Info("[FullscreenSwitch] Desabilitado na interface");
                    return;
                }

                var keysType = FindType("Microsoft.Xna.Framework.Input.Keys");
                var keyboardType = FindType("Microsoft.Xna.Framework.Input.Keyboard");
                var keyboardStateType = FindType("Microsoft.Xna.Framework.Input.KeyboardState");

                _keyboardGetStateMethod = keyboardType?.GetMethod(
                    "GetState", BindingFlags.Static | BindingFlags.Public, null, Type.EmptyTypes, null);
                _keyboardGetPressedKeysMethod = keyboardStateType?.GetMethod(
                    "GetPressedKeys", InstanceFlags, null, Type.EmptyTypes, null);

                if (keysType == null || _keyboardGetStateMethod == null || _keyboardGetPressedKeysMethod == null)
                {
                    AsherLog.Warning("[FullscreenSwitch] API de teclado do XNA/FNA nao encontrada");
                    return;
                }

                var shortcut = string.IsNullOrWhiteSpace(config.FullscreenShortcut)
                    ? DefaultShortcut
                    : config.FullscreenShortcut;

                if (!TryParseShortcut(shortcut, keysType, out var modifierGroups, out var mainKeyName))
                {
                    AsherLog.Warning($"[FullscreenSwitch] Atalho invalido: '{shortcut}'");
                    return;
                }

                _requiredModifierGroups = modifierGroups;
                _mainKeyName = mainKeyName;

                var game1Type = FindType("Dust.Game1");
                _settingsField = game1Type?.GetField("settings", StaticFlags);
                _graphicsField = game1Type?.GetField("graphics", StaticFlags);

                if (_settingsField == null || _graphicsField == null)
                {
                    AsherLog.Warning("[FullscreenSwitch] Game1.settings/Game1.graphics nao encontrados");
                    return;
                }

                _settingsFullScreenProperty = _settingsField.FieldType.GetProperty("FullScreen", InstanceFlags);
                _graphicsIsFullScreenProperty = _graphicsField.FieldType.GetProperty("IsFullScreen", InstanceFlags);
                _graphicsApplyChangesMethod = _graphicsField.FieldType.GetMethod(
                    "ApplyChanges", InstanceFlags, null, Type.EmptyTypes, null);

                if (_settingsFullScreenProperty == null ||
                    _graphicsIsFullScreenProperty == null ||
                    _graphicsApplyChangesMethod == null)
                {
                    AsherLog.Warning("[FullscreenSwitch] Membros de fullscreen nao encontrados");
                    return;
                }

                var tickMethod = ResolveDeclaredMethod(game1Type, "Tick");
                if (tickMethod == null)
                {
                    AsherLog.Warning("[FullscreenSwitch] Game.Tick nao encontrado");
                    return;
                }

                harmony.Patch(tickMethod,
                    prefix: new HarmonyMethod(typeof(FullscreenSwitchPatch), nameof(OnTick)));

                AsherLog.Info($"[FullscreenSwitch] Ativo; atalho '{shortcut}'");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[FullscreenSwitch] Erro ao aplicar patch: {ex.Message}");
            }
        }

        private static void OnTick()
        {
            if (_mainKeyName == null)
                return;

            try
            {
                var state = _keyboardGetStateMethod.Invoke(null, null);
                var keys = _keyboardGetPressedKeysMethod.Invoke(state, null) as Array;
                if (keys == null)
                    return;

                var pressed = new HashSet<string>(StringComparer.Ordinal);
                foreach (var key in keys)
                {
                    var name = key?.ToString();
                    if (!string.IsNullOrEmpty(name))
                        pressed.Add(name);
                }

                var chordDown = pressed.Contains(_mainKeyName);
                if (chordDown)
                {
                    foreach (var group in _requiredModifierGroups)
                    {
                        if (!group.Overlaps(pressed))
                        {
                            chordDown = false;
                            break;
                        }
                    }
                }

                if (chordDown && !_chordWasDown)
                    ToggleFullScreen();

                _chordWasDown = chordDown;
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[FullscreenSwitch] Erro durante execucao: {ex.Message}");
            }
        }

        private static void ToggleFullScreen()
        {
            var settings = _settingsField.GetValue(null);
            var graphics = _graphicsField.GetValue(null);
            if (settings == null || graphics == null)
                return;

            var target = !(bool)_graphicsIsFullScreenProperty.GetValue(graphics, null);

            _graphicsIsFullScreenProperty.SetValue(graphics, target, null);
            _settingsFullScreenProperty.SetValue(settings, target, null);
            _graphicsApplyChangesMethod.Invoke(graphics, null);

            AsherLog.Info($"[FullscreenSwitch] Alternado para {(target ? "fullscreen" : "windowed")}");
        }

        private static bool TryParseShortcut(
            string shortcut, Type keysType, out List<HashSet<string>> modifierGroups, out string mainKeyName)
        {
            modifierGroups = new List<HashSet<string>>();
            mainKeyName = null;

            if (string.IsNullOrWhiteSpace(shortcut))
                return false;

            foreach (var token in shortcut.Split('+'))
            {
                var name = token.Trim();
                if (name.Length == 0)
                    continue;

                var modifierGroup = GetModifierGroup(name);
                if (modifierGroup != null)
                {
                    modifierGroups.Add(modifierGroup);
                    continue;
                }

                if (mainKeyName != null)
                    return false;

                if (!TryNormalizeKey(keysType, name, out mainKeyName))
                    return false;
            }

            return mainKeyName != null;
        }

        private static HashSet<string> GetModifierGroup(string name)
        {
            if (name.Equals("alt", StringComparison.OrdinalIgnoreCase))
                return new HashSet<string>(StringComparer.Ordinal) { "LeftAlt", "RightAlt" };

            if (name.Equals("ctrl", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("control", StringComparison.OrdinalIgnoreCase))
            {
                return new HashSet<string>(StringComparer.Ordinal) { "LeftControl", "RightControl" };
            }

            if (name.Equals("shift", StringComparison.OrdinalIgnoreCase))
                return new HashSet<string>(StringComparer.Ordinal) { "LeftShift", "RightShift" };

            return null;
        }

        /// <summary>
        /// Accepts the names produced by the manager UI and returns the canonical XNA enum name
        /// so comparisons use the same spelling as Keys.ToString().
        /// </summary>
        private static bool TryNormalizeKey(Type keysType, string name, out string canonicalName)
        {
            canonicalName = null;

            if (name.Equals("esc", StringComparison.OrdinalIgnoreCase))
                name = "Escape";
            else if (name.Equals("backspace", StringComparison.OrdinalIgnoreCase))
                name = "Back";
            else if (name.Equals("del", StringComparison.OrdinalIgnoreCase))
                name = "Delete";
            else if (name.Equals("return", StringComparison.OrdinalIgnoreCase))
                name = "Enter";
            else if (name == " ")
                name = "Space";
            else if (name.Length == 1 && char.IsLetter(name[0]))
                name = name.ToUpperInvariant();
            else if (name.Length == 1 && char.IsDigit(name[0]))
                name = "D" + name;

            try
            {
                canonicalName = Enum.Parse(keysType, name, true).ToString();
                return true;
            }
            catch (ArgumentException)
            {
                return false;
            }
        }

        private static Config LoadConfig()
        {
            var path = Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                "Asher", "Mods", "config", ConfigFileName);

            if (!File.Exists(path))
            {
                return new Config
                {
                    FullscreenShortcutEnabled = true,
                    FullscreenShortcut = DefaultShortcut
                };
            }

            try
            {
                var serializer = new JavaScriptSerializer();
                var config = serializer.Deserialize<Config>(File.ReadAllText(path));

                if (config == null)
                    return new Config { FullscreenShortcutEnabled = true, FullscreenShortcut = DefaultShortcut };

                if (string.IsNullOrWhiteSpace(config.FullscreenShortcut))
                    config.FullscreenShortcut = DefaultShortcut;

                return config;
            }
            catch (Exception ex)
            {
                AsherLog.Warning($"[FullscreenSwitch] Configuracao invalida em {path}: {ex.Message}");
                return new Config { FullscreenShortcutEnabled = true, FullscreenShortcut = DefaultShortcut };
            }
        }

        private static MethodInfo ResolveDeclaredMethod(Type type, string methodName)
        {
            if (type == null)
                return null;

            var candidate = type.GetMethod(methodName, InstanceFlags);
            if (candidate == null)
                return null;

            var declaringType = candidate.DeclaringType;
            if (declaringType == null || candidate.ReflectedType == declaringType)
                return candidate;

            return declaringType.GetMethod(methodName, InstanceFlags | BindingFlags.DeclaredOnly)
                ?? candidate;
        }

        private static Type FindType(string fullName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var type = assembly.GetType(fullName);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // Dynamic or partially loaded assemblies can throw; ignore them.
                }
            }

            return null;
        }

        private sealed class Config
        {
            public bool FullscreenShortcutEnabled { get; set; }
            public string FullscreenShortcut { get; set; }
        }
    }
}
