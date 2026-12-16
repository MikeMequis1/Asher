using System;
using System.Linq;
using System.Reflection;
using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;

namespace Asher.Patching.IntroSkipper
{
    /// <summary>
    /// Skips startup splashes (including ESRB) and intro video, then jumps straight to the main
    /// menu "Press A" screen. Menu music is deferred until initLoaded so Music::Play works.
    /// DrawStartup is suppressed only after a black clear succeeds, with automatic fallback to
    /// the original draw when clearing is unavailable.
    /// </summary>
    public sealed class IntroSkipperPatch : BaseAsherPatchModule
    {
        private static IntroSkipDriver _driver;

        public static bool Enabled { get; set; }

        public override void Apply(Harmony harmony)
        {
            if (!Enabled)
                return;

            try
            {
                var game1Type = GetGame1Type();
                if (game1Type == null)
                {
                    AsherLog.Warning("[IntroSkipper] Não foi possível encontrar Dust.Game1");
                    return;
                }

                if (!TryResolveTargets(game1Type, out var drawStartupMethod, out var updateMethod, out var diagnostic))
                {
                    AsherLog.Warning(diagnostic);
                    return;
                }

                harmony.Patch(
                    drawStartupMethod,
                    prefix: new HarmonyMethod(typeof(IntroSkipperPatch), nameof(DrawStartupPrefix)));
                harmony.Patch(
                    updateMethod,
                    postfix: new HarmonyMethod(typeof(IntroSkipperPatch), nameof(UpdatePostfix)));

                _driver = new IntroSkipDriver(
                    GetGame1Type,
                    AsherLog.Warning,
                    AsherLog.Error,
                    AsherLog.Info);

                AsherLog.Info("[IntroSkipper] Patch aplicado em Game1.Update e Game1.DrawStartup");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[IntroSkipper] Erro ao aplicar patch: {ex.Message}");
            }
        }

        internal static bool TryResolveTargets(
            Type game1Type,
            out MethodInfo drawStartupMethod,
            out MethodInfo updateMethod,
            out string diagnostic)
        {
            drawStartupMethod = null;
            updateMethod = null;
            diagnostic = string.Empty;

            if (game1Type == null)
            {
                diagnostic = "[IntroSkipper] Dust.Game1 não encontrado; patch não será aplicado";
                return false;
            }

            drawStartupMethod = game1Type.GetMethod(
                "DrawStartup",
                BindingFlags.Instance | BindingFlags.NonPublic);

            updateMethod = game1Type.GetMethod(
                "Update",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

            if (drawStartupMethod == null)
            {
                diagnostic = "[IntroSkipper] Game1.DrawStartup não encontrado; patch não será aplicado";
                return false;
            }

            if (updateMethod == null)
            {
                diagnostic = "[IntroSkipper] Game1.Update não encontrado; patch não será aplicado";
                return false;
            }

            return true;
        }

        internal static bool DrawStartupPrefix(object __instance)
        {
            return _driver == null || !_driver.TrySuppressStartupDraw(__instance);
        }

        private static void UpdatePostfix(object __instance)
        {
            _driver?.TryApplySkip(__instance);
        }

        private static Type GetGame1Type()
        {
            return AppDomain.CurrentDomain
                .GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "DustAET")
                ?.GetType("Dust.Game1");
        }
    }
}
