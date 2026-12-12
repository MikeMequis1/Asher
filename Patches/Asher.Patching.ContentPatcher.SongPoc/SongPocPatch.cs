using Asher.ContentPatcher.SongPoc;
using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

namespace Asher.Patching.ContentPatcher.SongPoc
{
    /// <summary>
    /// Isolated Song PoC. It wraps the game's ContentManager fields exactly like v1, but only serves
    /// voice/Narration/narration_000 from a separate song-poc.json manifest.
    /// </summary>
    public sealed class SongPocPatch : BaseAsherPatchModule
    {
        private const string Game1TypeName = "Dust.Game1";
        private const string ContentManagerTypeName = "Microsoft.Xna.Framework.Content.ContentManager";

        private static readonly object ManagersSync = new object();
        private static readonly List<SongPocContentManager> Managers =
            new List<SongPocContentManager>();

        private static SongPocOptions? _options;
        private static bool _exitHookInstalled;

        public override void Apply(Harmony harmony)
        {
            var gameFolder = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            var config = SongPocConfig.Load(gameFolder);
            if (config == null || !config.Enabled)
            {
                AsherLog.Info("[SongPoC] disabled or no song-poc.json; no hooks installed");
                return;
            }

            var patchesRoot = Path.Combine(gameFolder, "Asher", "patches");
            var entry = new SongReplacementEntry(
                config.Target,
                config.Type,
                config.FromFile,
                config.Enabled);

            if (!SongReplacementPlanner.TryCreate(patchesRoot, entry, out var plan, out var error))
            {
                AsherLog.Warning("[SongPoC] invalid config: " + error);
                return;
            }

            if (plan!.Type != SongReplacementType.Song)
            {
                AsherLog.Warning("[SongPoC] config type is not Song; no hooks installed");
                return;
            }

            var duration = config.DurationMilliseconds > 0
                ? TimeSpan.FromMilliseconds(config.DurationMilliseconds)
                : TimeSpan.FromSeconds(62);

            _options = new SongPocOptions(
                plan!,
                new XnaSongFactory(duration),
                new XnaSongPlayback(),
                AsherLog.Info,
                AsherLog.Warning);

            try
            {
                var game1 = ResolveType(Game1TypeName);
                if (game1 == null)
                {
                    AsherLog.Error("[SongPoC] Dust.Game1 not found");
                    return;
                }

                var ctor = game1.GetConstructor(
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null,
                    Type.EmptyTypes,
                    null);

                if (ctor == null)
                {
                    AsherLog.Error("[SongPoC] Dust.Game1 parameterless constructor not found");
                    return;
                }

                harmony.Patch(
                    ctor,
                    postfix: new HarmonyMethod(typeof(SongPocPatch), nameof(CtorPostfix)));

                AsherLog.Info(
                    "[SongPoC] hook installed; target=" + plan!.Target +
                    " file=" + plan.FullPath);
            }
            catch (Exception ex)
            {
                AsherLog.Error("[SongPoC] apply failed: " + ex);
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
                    var patched = SongPocContentManager.CreateFrom(gameContent, _options);
                    if (patched != null)
                    {
                        game.Content = patched;
                        Register(patched);
                    }
                }

                AsherLog.Info(
                    "[SongPoC] content managers wrapped=" + wrapped +
                    " Game.Content=" + (game.Content is SongPocContentManager));
            }
            catch (Exception ex)
            {
                AsherLog.Error("[SongPoC] ctor postfix failed: " + ex.Message);
            }
        }

        private static int WrapContentManagers(object game1, SongPocOptions options)
        {
            var wrapped = 0;
            var fields = game1.GetType().GetFields(
                BindingFlags.Instance | BindingFlags.Static |
                BindingFlags.Public | BindingFlags.NonPublic);

            foreach (var field in fields)
            {
                if (!IsContentManagerField(field.FieldType))
                    continue;

                if (field.GetValue(game1) is not ContentManager current)
                    continue;

                var patched = SongPocContentManager.CreateFrom(current, options);
                if (patched == null)
                    continue;

                field.SetValue(game1, patched);
                Register(patched);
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

        private static void Register(SongPocContentManager manager)
        {
            lock (ManagersSync)
            {
                Managers.Add(manager);

                if (_exitHookInstalled)
                    return;

                AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
                _exitHookInstalled = true;
            }
        }

        private static void OnProcessExit(object? sender, EventArgs e)
        {
            SongPocContentManager[] managers;
            lock (ManagersSync)
            {
                managers = Managers.ToArray();
                Managers.Clear();
            }

            foreach (var manager in managers)
            {
                try { manager.ForceDispose(); }
                catch { }
            }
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
