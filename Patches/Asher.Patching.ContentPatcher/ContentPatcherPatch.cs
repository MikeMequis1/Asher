using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// Replaces the game's <c>ContentManager</c> fields on <c>Dust.Game1</c> with a
    /// <see cref="PatchedContentManager"/> whose <c>Load&lt;T&gt;</c> override swaps assets listed
    /// in <c>&lt;game&gt;/Asher/patches/content.json</c>.
    ///
    /// Why not patch <c>ContentManager.Load&lt;T&gt;</c> directly: it is a generic method in the
    /// GAC XNA assembly, and Harmony/MonoMod cannot import its generic parameter when building the
    /// detour wrapper (NotImplementedException / NotSupportedException). Subclassing avoids that
    /// entirely — the override is ordinary C#.
    /// </summary>
    public sealed class ContentPatcherPatch : BaseAsherPatchModule
    {
        private const string Game1TypeName = "Dust.Game1";
        private const string ContentManagerTypeName = "Microsoft.Xna.Framework.Content.ContentManager";

        public static bool Enabled { get; set; }

        private static int _wrappedCount;

        public override void Apply(Harmony harmony)
        {
            if (!Enabled)
                return;

            try
            {
                var gameFolder = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
                ContentPatchRegistry.Initialize(gameFolder);

                var game1Type = ResolveType(Game1TypeName);
                if (game1Type == null)
                {
                    AsherLog.Error("[ContentPatcher] Dust.Game1 type not found");
                    return;
                }

                var ctor = game1Type.GetConstructor(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    Type.EmptyTypes,
                    null);

                if (ctor == null)
                {
                    AsherLog.Error("[ContentPatcher] Dust.Game1 parameterless constructor not found");
                    return;
                }

                // DIAGNOSTIC: dump every Game1 method and its return type once.
                try
                {
                    var names = game1Type
                        .GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Where(m => !m.IsSpecialName)
                        .Select(m => $"{m.Name}:{m.ReturnType.Name}({m.GetParameters().Length})")
                        .Distinct()
                        .OrderBy(n => n);
                    AsherLog.Info("[ContentPatcher] Game1 methods: " + string.Join(", ", names));
                }
                catch (Exception ex)
                {
                    AsherLog.Warning($"[ContentPatcher] method dump failed: {ex.Message}");
                }

                harmony.Patch(
                    ctor,
                    postfix: new HarmonyMethod(typeof(ContentPatcherPatch), nameof(Game1CtorPostfix)));

                // Content managers are assigned later (SetResources / Initialize / LoadContent).
                // Hook all of them with the same idempotent wrapper so we replace the managers
                // before any asset is loaded.
                var postfix = new HarmonyMethod(typeof(ContentPatcherPatch), nameof(Game1CtorPostfix));
                var hookedNames = new List<string> { ".ctor" };

                foreach (var methodName in new[] { "SetResources", "Initialize", "LoadInitContent", "LoadContent" })
                {
                    var method = game1Type.GetMethod(
                        methodName,
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                        null,
                        Type.EmptyTypes,
                        null);

                    if (method == null)
                        continue;

                    harmony.Patch(
                        method,
                        prefix: new HarmonyMethod(typeof(ContentPatcherPatch), nameof(LoadContentPrefix)),
                        postfix: postfix);
                    hookedNames.Add(methodName);
                }

                // Also intercept any parameterless getter that returns a ContentManager: these
                // are how Dust hands content managers to the rest of the game, so wrapping the
                // result guarantees patched managers are used even if fields are set late.
                var cmType = ResolveType(ContentManagerTypeName);
                if (cmType != null)
                {
                    var getterPostfix = new HarmonyMethod(
                        typeof(ContentPatcherPatch), nameof(ContentGetterPostfix));

                    foreach (var method in game1Type.GetMethods(
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        if (method.IsGenericMethodDefinition || method.GetParameters().Length != 0)
                            continue;

                        if (!cmType.IsAssignableFrom(method.ReturnType))
                            continue;

                        try
                        {
                            harmony.Patch(method, postfix: getterPostfix);
                            hookedNames.Add(method.Name);
                        }
                        catch (Exception ex)
                        {
                            AsherLog.Warning($"[ContentPatcher] Could not hook getter {method.Name}: {ex.Message}");
                        }
                    }

                    // XNA's Game.Content is the primary content manager; Dust uses it for the
                    // main menu. Patch the declared method on Game (Harmony requires this).
                    var gameType = ResolveType("Microsoft.Xna.Framework.Game");
                    var contentGetter = gameType?.GetProperty(
                        "Content",
                        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetGetMethod(true);

                    if (contentGetter != null)
                    {
                        try
                        {
                            harmony.Patch(contentGetter, postfix: getterPostfix);
                            hookedNames.Add($"{gameType!.Name}.get_Content");
                        }
                        catch (Exception ex)
                        {
                            AsherLog.Warning($"[ContentPatcher] Could not hook Game.Content: {ex.Message}");
                        }
                    }
                }

                AsherLog.Info(
                    $"[ContentPatcher] Hooked Dust.Game1 [{string.Join(", ", hookedNames)}] for " +
                    $"{ContentPatchRegistry.ReplacementCount} replacement(s)");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[ContentPatcher] Failed to apply patch: {ex}");
            }
        }

        private static void Game1CtorPostfix(object __instance)
        {
            if (!Enabled || __instance == null)
                return;

            try
            {
                _wrappedCount = 0;

                if (!_dumpedFields)
                {
                    _dumpedFields = true;
                    var type = __instance.GetType();
                    var allFields = type.GetFields(
                        BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    AsherLog.Info(
                        $"[ContentPatcher] __instance type='{type.FullName}' assembly='{type.Assembly.GetName().Name}' " +
                        $"fieldCount={allFields.Length}");
                    AsherLog.Info(
                        "[ContentPatcher] field names: " +
                        string.Join(", ", allFields.Select(f => f.Name)));
                }

                var total = WrapContentManagers(__instance);
                if (_wrappedCount > 0)
                    AsherLog.Info($"[ContentPatcher] Wrapped {_wrappedCount}/{total} ContentManager field(s)");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[ContentPatcher] Failed to wrap ContentManagers: {ex.Message}");
            }
        }

        private static bool _dumpedFields;

        /// <summary>Diagnostic prefix: report how many ContentManager fields are already set.</summary>
        private static void LoadContentPrefix(object __instance)
        {
            if (!Enabled || __instance == null)
                return;

            try
            {
                var fields = __instance.GetType().GetFields(
                    BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

                var contentFields = fields.Where(f => IsContentManagerField(f.FieldType)).ToList();
                var set = contentFields.Count(f => f.GetValue(__instance) != null);
                AsherLog.Info($"[ContentPatcher] {__instance.GetType().Name} prefix: {set}/{contentFields.Count} ContentManager fields set");
            }
            catch
            {
                // ignore
            }
        }

        private static void ContentGetterPostfix(ref object __result)
        {
            if (!Enabled || __result == null || __result is PatchedContentManager)
                return;

            try
            {
                var patched = PatchedContentManager.CreateFrom(__result);
                if (patched != null)
                    __result = patched;
            }
            catch (Exception ex)
            {
                AsherLog.Warning($"[ContentPatcher] Could not wrap getter result: {ex.Message}");
            }
        }
        private static int WrapContentManagers(object game1)
        {
            var contentManagerType = ResolveType(ContentManagerTypeName);
            if (contentManagerType == null)
            {
                AsherLog.Warning("[ContentPatcher] ContentManager type not found");
                return 0;
            }

            var fields = game1.GetType().GetFields(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            var candidateCount = 0;
            var logged = false;

            foreach (var field in fields)
            {
                // Match by full type name; the game's XNA copy may be a different CLR type
                // instance than the one we resolved at runtime.
                if (!IsContentManagerField(field.FieldType))
                    continue;

                candidateCount++;

                var current = field.GetValue(game1);
                if (!logged)
                {
                    logged = true;
                    AsherLog.Info(
                        $"[ContentPatcher] field '{field.Name}' type='{field.FieldType.AssemblyQualifiedName}' " +
                        $"value={(current == null ? "null" : current.GetType().AssemblyQualifiedName)}");
                }

                if (current == null || current is PatchedContentManager)
                    continue;

                var patched = PatchedContentManager.CreateFrom(current);
                if (patched == null)
                {
                    AsherLog.Warning($"[ContentPatcher] Could not wrap field '{field.Name}'");
                    continue;
                }

                field.SetValue(game1, patched);
                _wrappedCount++;
            }

            return candidateCount;
        }

        private static bool IsContentManagerField(Type fieldType)
        {
            var t = fieldType;
            while (t != null)
            {
                if (t.FullName == ContentManagerTypeName)
                    return true;
                t = t.BaseType;
            }

            return false;
        }

        private static Type? ResolveType(string typeName)
        {
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    var type = assembly.GetType(typeName, false);
                    if (type != null)
                        return type;
                }
                catch
                {
                    // Ignore broken assembly lookups.
                }
            }

            return null;
        }
    }
}
