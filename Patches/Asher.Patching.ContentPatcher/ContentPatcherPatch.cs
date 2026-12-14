using Asher.SDK;
using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using Asher.Patching.ContentPatcher.V2;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using System;
using System.Collections.Generic;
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
    ///
    /// Timing: <c>Dust.Game1..ctor</c> creates and assigns all 13 static managers
    /// (Investigation 001, build 2a06ecbc). A postfix on the constructor therefore wraps every
    /// manager before the XNA game loop starts; no later method reassigns them.
    /// </summary>
    public sealed class ContentPatcherPatch : BaseAsherPatchModule
    {
        private const string Game1TypeName = "Dust.Game1";
        private const string ContentManagerTypeName = "Microsoft.Xna.Framework.Content.ContentManager";

        public static bool Enabled { get; set; }

        private static readonly object PostfixLogSync = new object();
        private static readonly HashSet<string> LoggedPostfixes = new HashSet<string>();

        public override void Apply(Harmony harmony)
        {
            AsherLog.Info($"[ContentPatcher] Apply started (Enabled={Enabled})");

            if (!Enabled)
            {
                AsherLog.Info("[ContentPatcher] Disabled by config; no hooks installed");
                return;
            }

            try
            {
                var gameFolder = AsherEnvironment.GamePath.TrimEnd('\\', '/');

                var v2Status = ContentPatcherV2Runtime.TryActivate(gameFolder);
                if (v2Status == V2ActivationStatus.Failed)
                {
                    AsherLog.Error(
                        "[ContentPatcher] v2 was requested but is invalid; no hooks installed " +
                        "(v1 is not used as a fallback)");
                    return;
                }

                if (v2Status == V2ActivationStatus.NotRequested)
                {
                    ContentPatchRegistry.Initialize(gameFolder);
                    AsherLog.Info(
                        $"[ContentPatcher] Loaded {ContentPatchRegistry.ReplacementCount} v1 replacement(s)");
                }
                else
                {
                    AsherLog.Info("[ContentPatcher] v2 manifest detected; using the v2 loader path");
                }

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

                harmony.Patch(
                    ctor,
                    postfix: new HarmonyMethod(typeof(ContentPatcherPatch), nameof(CtorPostfix)));

                AsherLog.Info(
                    $"[ContentPatcher] Hook installed: {Game1TypeName}..ctor " +
                    $"(token 0x{ctor.MetadataToken:X8})");

                var replacementCount = v2Status == V2ActivationStatus.Activated
                    ? ContentPatcherV2Runtime.ReplacementCount
                    : ContentPatchRegistry.ReplacementCount;

                AsherLog.Info(
                    $"[ContentPatcher] Hooks installed for {replacementCount} replacement(s)");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[ContentPatcher] Failed to apply patch: {ex}");
            }
        }

        private static void CtorPostfix(object __instance)
        {
            if (!Enabled || __instance == null)
                return;

            if (__instance is not Game game)
            {
                AsherLog.Error(
                    $"[ContentPatcher] Ctor postfix instance is '{__instance.GetType().FullName}', not an XNA Game");
                return;
            }

            LogPostfixOnce(".ctor");

            try
            {
                var wrapped = WrapContentManagers(__instance, out var found, out var alreadyWrapped, out var failed);
                AsherLog.Info(
                    $"[ContentPatcher] {__instance.GetType().Name} content managers: " +
                    $"found={found} wrapped={wrapped} already={alreadyWrapped} failed={failed}");

                WrapGameContent(game);
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[ContentPatcher] Ctor postfix failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Replaces Game.Content once, after the game constructor configured its RootDirectory.
        /// Dust does not reassign Content later, so the wrapper keeps its identity and cache for the
        /// whole session. Must run at most once; an existing wrapper is left untouched.
        /// </summary>
        private static void WrapGameContent(Game game)
        {
            var current = game.Content;
            if (current == null)
            {
                AsherLog.Warning("[ContentPatcher] Game.Content is null; not wrapped");
                return;
            }

            if (current is PatchedContentManager || current is V2PatchedContentManager)
            {
                AsherLog.Info("[ContentPatcher] Game.Content is already wrapped; skipping");
                return;
            }

            var rootDirectory = current.RootDirectory;
            if (string.IsNullOrEmpty(rootDirectory))
            {
                AsherLog.Warning(
                    "[ContentPatcher] Game.Content.RootDirectory is not configured; not wrapping");
                return;
            }

            var patched = WrapManager(current);
            if (patched == null)
            {
                AsherLog.Warning("[ContentPatcher] Could not wrap Game.Content (reason logged by CreateFrom)");
                return;
            }

            game.Content = patched;
            AsherLog.Info($"[ContentPatcher] Game.Content wrapped (root='{rootDirectory}')");
        }

        private static int WrapContentManagers(
            object game1,
            out int found,
            out int alreadyWrapped,
            out int failed)
        {
            found = 0;
            alreadyWrapped = 0;
            failed = 0;

            var fields = game1.GetType().GetFields(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            var wrapped = 0;

            foreach (var field in fields)
            {
                // Match by full type name; the game's XNA copy may be a different CLR type
                // instance than the one we resolved at runtime.
                if (!IsContentManagerField(field.FieldType))
                    continue;

                found++;

                var current = field.GetValue(game1);
                if (current == null)
                {
                    failed++;
                    AsherLog.Warning($"[ContentPatcher] Field '{field.Name}' is null; not wrapped");
                    continue;
                }

                if (current is PatchedContentManager || current is V2PatchedContentManager)
                {
                    alreadyWrapped++;
                    continue;
                }

                try
                {
                    var patched = WrapManager(current);
                    if (patched == null)
                    {
                        failed++;
                        AsherLog.Warning(
                            $"[ContentPatcher] Could not wrap field '{field.Name}' " +
                            "(reason logged by CreateFrom)");
                        continue;
                    }

                    field.SetValue(game1, patched);
                    wrapped++;
                }
                catch (Exception ex)
                {
                    failed++;
                    AsherLog.Warning($"[ContentPatcher] Failed to wrap field '{field.Name}': {ex.Message}");
                }
            }

            return wrapped;
        }

        private static ContentManager WrapManager(object current)
        {
            if (ContentPatcherV2Runtime.Active)
                return V2PatchedContentManager.CreateFrom(current);

            return PatchedContentManager.CreateFrom(current);
        }

        private static void LogPostfixOnce(string methodName)
        {
            lock (PostfixLogSync)
            {
                if (!LoggedPostfixes.Add(methodName))
                    return;
            }

            AsherLog.Info($"[ContentPatcher] Ctor postfix executed: {Game1TypeName}{methodName}");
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
