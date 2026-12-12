using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;
using System;
using System.Linq;
using System.Reflection;

namespace Asher.Patching.DisableAirSeek
{
    /// <summary>
    /// Forces Character.SeekBounds to report "out of bounds", which removes the aerial
    /// Dust Storm target seeking.
    /// </summary>
    public sealed class DisableAirSeekPatch : BaseAsherPatchModule
    {
        public static bool Enabled { get; set; }

        public override void Apply(Harmony harmony)
        {
            if (!Enabled)
            {
                AsherLog.Info("[DisableAirSeek] Patch desabilitado por configuracao");
                return;
            }

            try
            {
                var characterType = GetType("Dust.CharClasses.Character");
                var seekBoundsMethod = characterType?.GetMethod(
                    "SeekBounds",
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

                if (seekBoundsMethod == null)
                {
                    AsherLog.Warning("[DisableAirSeek] Nao foi possivel encontrar Character.SeekBounds");
                    return;
                }

                harmony.Patch(seekBoundsMethod,
                    prefix: new HarmonyMethod(typeof(DisableAirSeekPatch), nameof(SeekBoundsPrefix)));

                AsherLog.Info($"[DisableAirSeek] Patched {seekBoundsMethod.DeclaringType?.FullName}.{seekBoundsMethod.Name}");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[DisableAirSeek] Erro ao aplicar patch: {ex.Message}");
            }
        }

        private static bool SeekBoundsPrefix(ref bool __result)
        {
            __result = false;
            return false;
        }

        private static Type GetType(string fullName)
        {
            return AppDomain.CurrentDomain
                .GetAssemblies()
                .FirstOrDefault(a => a.GetName().Name == "DustAET")
                ?.GetType(fullName);
        }
    }
}
