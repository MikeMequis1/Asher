using System;
using System.Linq;
using System.Reflection;
using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;

namespace Asher.Patching.OverheatDisabler
{
    /// <summary>
    /// Prevents Dust Storm from overheating by capping overHeating before SpinBlade runs.
    /// </summary>
    public sealed class OverheatDisablerPatch : BaseAsherPatchModule
    {
        public static bool Enabled { get; set; }

        public override void Apply(Harmony harmony)
        {
            if (!Enabled)
                return;

            try
            {
                var characterType = GetCharacterType();
                var spinBladeMethod = characterType?.GetMethod(
                    "SpinBlade",
                    BindingFlags.Instance | BindingFlags.NonPublic);

                if (spinBladeMethod == null)
                {
                    AsherLog.Warning("[OverheatDisabler] Não foi possível encontrar Character.SpinBlade");
                    return;
                }

                harmony.Patch(
                    spinBladeMethod,
                    prefix: new HarmonyMethod(typeof(OverheatDisablerPatch), nameof(SpinBladePrefix)));
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[OverheatDisabler] Erro ao aplicar patch: {ex.Message}");
            }
        }

        private static void SpinBladePrefix()
        {
            try
            {
                var game1Type = GetGame1Type();
                if (game1Type == null)
                    return;

                var stats = game1Type.GetField(
                        "stats",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    ?.GetValue(null);

                if (stats == null)
                    return;

                var statsType = stats.GetType();
                var overHeatingField = statsType.GetField(
                    "overHeating",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                if (overHeatingField == null || !TryGetIsSpinning(statsType, stats, out bool isSpinning))
                    return;

                float overHeating = (float)overHeatingField.GetValue(stats)!;
                float frameTime = (float)game1Type.GetField(
                        "FrameTime",
                        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!
                    .GetValue(null)!;

                if (isSpinning && overHeating + frameTime > 5f)
                    overHeatingField.SetValue(stats, 5f - frameTime);
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[OverheatDisabler] Erro durante execução: {ex.Message}");
            }
        }

        /// <summary>
        /// Reads the spin flag. The Windows build exposes it as the field "isSpinning";
        /// the Linux/FNA build exposes it as the property "isSpinning" (backing field
        /// "_isSpinning"). Tries all three so the patch works on both runtimes.
        /// </summary>
        private static bool TryGetIsSpinning(Type statsType, object stats, out bool isSpinning)
        {
            isSpinning = false;

            var field = statsType.GetField(
                            "isSpinning",
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                        ?? statsType.GetField(
                            "_isSpinning",
                            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            if (field != null)
            {
                isSpinning = (bool)field.GetValue(stats)!;
                return true;
            }

            var property = statsType.GetProperty(
                "isSpinning",
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

            if (property != null && property.CanRead)
            {
                isSpinning = (bool)property.GetValue(stats)!;
                return true;
            }

            return false;
        }

        private static Type? GetGame1Type()
        {
            return AppDomain.CurrentDomain
                .GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "DustAET")
                ?.GetType("Dust.Game1");
        }

        private static Type? GetCharacterType()
        {
            return AppDomain.CurrentDomain
                .GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "DustAET")
                ?.GetType("Dust.CharClasses.Character");
        }
    }
}
