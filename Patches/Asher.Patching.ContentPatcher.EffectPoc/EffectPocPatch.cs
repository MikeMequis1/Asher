using Asher.ContentPatcher.EffectPoc;
using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using System;
using System.IO;
using System.Reflection;

namespace Asher.Patching.ContentPatcher.EffectPoc
{
    /// <summary>
    /// Isolated Effect PoC. It wraps the game's ContentManager fields exactly like v1, but only
    /// serves a single Effect target from a separate effect-poc.json manifest.
    /// </summary>
    public sealed class EffectPocPatch : BaseAsherPatchModule
    {
        private const string Game1TypeName = "Dust.Game1";
        private const string ContentManagerTypeName = "Microsoft.Xna.Framework.Content.ContentManager";

        private static EffectPocOptions? _options;

        public override void Apply(Harmony harmony)
        {
            var gameFolder = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            var config = EffectPocConfig.Load(gameFolder);
            if (config == null || !config.Enabled)
            {
                AsherLog.Info("[EffectPoC] disabled or no effect-poc.json; no hooks installed");
                return;
            }

            var patchesRoot = Path.Combine(gameFolder, "Asher", "patches");
            var entry = new EffectReplacementEntry(config.Target, config.Type, config.FromFile, config.Enabled);
            if (!EffectReplacementPlanner.TryCreate(patchesRoot, entry, out var plan, out var error))
            {
                AsherLog.Warning("[EffectPoC] invalid config: " + error);
                return;
            }

            _options = new EffectPocOptions(plan!, AsherLog.Info, AsherLog.Warning);

            try
            {
                var game1 = ResolveType(Game1TypeName);
                if (game1 == null)
                {
                    AsherLog.Error("[EffectPoC] Dust.Game1 not found");
                    return;
                }

                var ctor = game1.GetConstructor(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    Type.EmptyTypes,
                    null);

                if (ctor == null)
                {
                    AsherLog.Error("[EffectPoC] Dust.Game1 parameterless constructor not found");
                    return;
                }

                harmony.Patch(
                    ctor,
                    postfix: new HarmonyMethod(typeof(EffectPocPatch), nameof(CtorPostfix)));

                AsherLog.Info("[EffectPoC] hook installed; target=" + plan!.Target + " file=" + plan.FullPath);
            }
            catch (Exception ex)
            {
                AsherLog.Error("[EffectPoC] apply failed: " + ex);
            }
        }

        private static void CtorPostfix(object __instance)
        {
            if (_options == null || __instance is not Game game)
                return;

            try
            {
                var wrapped = WrapContentManagers(__instance, _options);

                var gameContent = game.Content;
                if (gameContent != null && !string.IsNullOrEmpty(gameContent.RootDirectory))
                {
                    var patched = EffectPocContentManager.CreateFrom(gameContent, _options);
                    if (patched != null)
                        game.Content = patched;
                }

                AsherLog.Info(
                    "[EffectPoC] content managers wrapped=" + wrapped +
                    " Game.Content=" + (game.Content is EffectPocContentManager));
            }
            catch (Exception ex)
            {
                AsherLog.Error("[EffectPoC] ctor postfix failed: " + ex.Message);
            }
        }

        private static int WrapContentManagers(object game1, EffectPocOptions options)
        {
            var wrapped = 0;
            var fields = game1.GetType().GetFields(
                BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);

            foreach (var field in fields)
            {
                if (!IsContentManagerField(field.FieldType))
                    continue;

                if (field.GetValue(game1) is not ContentManager current)
                    continue;

                var patched = EffectPocContentManager.CreateFrom(current, options);
                if (patched == null)
                    continue;

                field.SetValue(game1, patched);
                wrapped++;
            }

            return wrapped;
        }

        private static bool IsContentManagerField(Type fieldType)
        {
            var type = fieldType;
            while (type != null)
            {
                if (type.FullName == ContentManagerTypeName)
                    return true;
                type = type.BaseType;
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
