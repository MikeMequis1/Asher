using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using HarmonyLib;
using System;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace Asher.Patching.PrevStateFix
{
    /// <summary>
    /// Clears PCManager's previous input states right after the game initializes.
    /// The game compares current and previous states; a non-default previous state produced by
    /// a prior screen makes InputKey.IsPressed throw a NullReferenceException.
    /// </summary>
    public sealed class PrevStateFixPatch : BaseAsherPatchModule
    {
        private const BindingFlags InstanceFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly string[] PrevFieldNames =
        {
            "prevHudKeyboardState",
            "prevHudMouseState",
            "prevPlayerKeyboardState",
            "prevPlayerMouseState",
            "prevShopKeyboardState",
            "prevShopMouseState",
            "prevWorldMapKeyboardState",
            "prevWorldMapMouseState"
        };

        private static int _applied;

        public static bool Enabled { get; set; }

        public override void Apply(Harmony harmony)
        {
            if (!Enabled)
            {
                AsherLog.Info("[PrevStateFix] Patch desabilitado por configuracao");
                return;
            }

            try
            {
                var game1Type = GetGame1Type();
                // PCManager only exists after the async LoadInitContent task, and a postfix on that
                // method is not executed by Harmony in this build (its prefix does run). The first
                // Tick happens after the loading thread finished and before Update handles input,
                // so it is the reliable point to apply the fix.
                var tickMethod = ResolveDeclaredMethod(game1Type, "Tick");

                if (tickMethod == null)
                {
                    AsherLog.Warning("[PrevStateFix] Nao foi possivel encontrar Game.Tick");
                    return;
                }

                harmony.Patch(tickMethod,
                    prefix: new HarmonyMethod(typeof(PrevStateFixPatch), nameof(OnTick)));

                AsherLog.Info($"[PrevStateFix] Patched {tickMethod.DeclaringType?.FullName}.{tickMethod.Name}");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[PrevStateFix] Erro ao aplicar patch: {ex.Message}");
            }
        }

        private static void OnTick()
        {
            if (Volatile.Read(ref _applied) != 0)
                return;

            ApplyFix("Tick");
        }

        private static void ApplyFix(string stage)
        {
            if (Interlocked.CompareExchange(ref _applied, 1, 0) != 0)
                return;

            try
            {
                var game1Type = GetGame1Type();
                var pcManager = game1Type
                    .GetField("pcManager", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    ?.GetValue(null);

                if (pcManager == null)
                {
                    Volatile.Write(ref _applied, 0);
                    return;
                }

                int reset = 0;
                foreach (var name in PrevFieldNames)
                {
                    var field = pcManager.GetType().GetField(name, InstanceFlags);
                    var value = field == null ? null : CreateDefaultState(field.FieldType);
                    if (field == null || value == null)
                    {
                        AsherLog.Warning($"[PrevStateFix] Campo {name} nao encontrado ou sem construtor padrao");
                        continue;
                    }

                    field.SetValue(pcManager, value);
                    reset++;
                }

                AsherLog.Info($"[PrevStateFix] {reset}/{PrevFieldNames.Length} estados resetados ({stage})");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[PrevStateFix] Erro durante execucao: {ex.Message}");
            }
        }

        /// <summary>
        /// MouseState is a value type (default instance). AlternateKeyboardLayouts only exposes a
        /// constructor taking a KeyboardState, so the argument is created as a default value.
        /// </summary>
        private static object CreateDefaultState(Type stateType)
        {
            if (stateType.IsValueType)
                return Activator.CreateInstance(stateType);

            var ctor = stateType.GetConstructors(InstanceFlags)
                .FirstOrDefault(c => c.GetParameters().Length == 1);
            if (ctor == null)
                return null;

            var parameterType = ctor.GetParameters()[0].ParameterType;
            var argument = parameterType.IsValueType ? Activator.CreateInstance(parameterType) : null;
            return ctor.Invoke(new[] { argument });
        }

        public static MethodInfo ResolveDeclaredMethod(Type type, string methodName)
        {
            if (type == null)
                return null;

            var candidate = type.GetMethod(methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (candidate == null)
                return null;

            var declaringType = candidate.DeclaringType;
            if (declaringType == null || candidate.ReflectedType == declaringType)
                return candidate;

            return declaringType.GetMethod(
                candidate.Name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                ?? candidate;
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
