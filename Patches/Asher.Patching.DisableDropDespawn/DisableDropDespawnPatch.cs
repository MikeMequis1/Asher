using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Asher.Patching.DisableDropDespawn
{
    /// <summary>
    /// Particle.Reset is non-virtual and the drop classes call it when their lifetime expires.
    /// In game (frame below zero) the reset is replaced by the droppable's initial frame value,
    /// which keeps the drop alive. Menu resets (frame not negative) keep the original behaviour.
    /// </summary>
    public sealed class DisableDropDespawnPatch : BaseAsherPatchModule
    {
        private const BindingFlags InstanceFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly Dictionary<string, float> KeptFrames = new Dictionary<string, float>
        {
            { "Coin", 12f },
            { "Equipment", 20f },
            { "Material", 20f }
        };

        private static readonly Dictionary<Type, FieldInfo> FrameFields = new Dictionary<Type, FieldInfo>();

        public static bool Enabled { get; set; }

        public override void Apply(Harmony harmony)
        {
            if (!Enabled)
            {
                AsherLog.Info("[DisableDropDespawn] Patch desabilitado por configuracao");
                return;
            }

            try
            {
                var particleType = GetType("Dust.Particles.Particle");
                var resetMethod = particleType?.GetMethod("Reset", InstanceFlags, null, Type.EmptyTypes, null);

                if (resetMethod == null)
                {
                    AsherLog.Warning("[DisableDropDespawn] Nao foi possivel encontrar Particle.Reset()");
                    return;
                }

                harmony.Patch(resetMethod,
                    prefix: new HarmonyMethod(typeof(DisableDropDespawnPatch), nameof(ResetPrefix)));

                AsherLog.Info($"[DisableDropDespawn] Patched {resetMethod.DeclaringType?.FullName}.{resetMethod.Name}");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[DisableDropDespawn] Erro ao aplicar patch: {ex.Message}");
            }
        }

        private static bool ResetPrefix(object __instance)
        {
            try
            {
                if (__instance == null)
                    return true;

                var instanceType = __instance.GetType();
                float keptFrame;
                if (!KeptFrames.TryGetValue(instanceType.Name, out keptFrame))
                    return true;

                var frameField = GetFrameField(instanceType);
                if (frameField == null)
                    return true;

                // Negative frame means the drop expired in game; menus reset with a non-negative frame.
                var frame = (float)frameField.GetValue(__instance);
                if (frame >= 0f)
                    return true;

                frameField.SetValue(__instance, keptFrame);
                return false;
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[DisableDropDespawn] Erro durante execucao: {ex.Message}");
                return true;
            }
        }

        private static FieldInfo GetFrameField(Type instanceType)
        {
            FieldInfo field;
            if (FrameFields.TryGetValue(instanceType, out field))
                return field;

            field = instanceType.GetField("frame", InstanceFlags);
            FrameFields[instanceType] = field;
            return field;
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
