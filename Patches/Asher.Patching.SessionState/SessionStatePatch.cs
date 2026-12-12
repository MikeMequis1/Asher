using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using Asher.SDK.Session;
using HarmonyLib;
using System;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace Asher.Patching.SessionState
{
    /// <summary>
    /// Harmony entry point for the session state provider. The Update postfix samples after the
    /// game has processed the frame; no game state is read from background threads.
    /// </summary>
    public sealed class SessionStatePatch : BaseAsherPatchModule
    {
        private static SessionStateProvider? _provider;
        private static Harmony? _harmony;
        private static MethodInfo? _updateMethod;
        private static MethodInfo? _disposeMethod;
        private static int _updateErrorLogged;

        public override void Apply(Harmony harmony)
        {
            if (_provider != null)
            {
                AsherLog.Warning("[SessionState] Provider already applied; skipping");
                return;
            }

            var game1Type = FindGame1Type();
            var binder = SessionMemberBinder.Bind(game1Type);
            if (!binder.IsUsable)
            {
                AsherLog.Error(
                    "[SessionState] Incompatible game assembly; provider not started. Missing: " +
                    string.Join(", ", binder.MissingRequired));
                return;
            }

            if (binder.MissingOptional.Count > 0)
            {
                AsherLog.Warning(
                    "[SessionState] Optional members unavailable (null in snapshots): " +
                    string.Join(", ", binder.MissingOptional));
            }

            try
            {
                _harmony = harmony;
                _updateMethod = binder.UpdateMethod;
                _provider = new SessionStateProvider(
                    new ReflectionSessionStateReader(binder),
                    new StopwatchSessionClock());
                _provider.Start();

                harmony.Patch(
                    binder.UpdateMethod!,
                    postfix: new HarmonyMethod(
                        typeof(SessionStatePatch),
                        nameof(AfterUpdate)));

                AsherLog.Info(
                    $"[SessionState] Hook installed: Dust.Game1.Update(GameTime) " +
                    $"(token 0x{binder.UpdateMethod!.MetadataToken:X8}, resolved by signature)");

                if (binder.DisposeMethod != null)
                {
                    try
                    {
                        harmony.Patch(
                            binder.DisposeMethod,
                            postfix: new HarmonyMethod(
                                typeof(SessionStatePatch),
                                nameof(AfterDispose)));
                        _disposeMethod = binder.DisposeMethod;
                        AsherLog.Info(
                            "[SessionState] Hook installed: Game.Dispose (shutdown cleanup)");
                    }
                    catch (Exception ex)
                    {
                        AsherLog.Warning(
                            $"[SessionState] Dispose hook not installed: {ex.Message}");
                    }
                }

                SessionStateHub.Register(_provider);
                AsherLog.Info("[SessionState] Provider started");
            }
            catch (Exception ex)
            {
                AsherLog.Error($"[SessionState] Failed to apply provider: {ex.Message}");
                Stop();
            }
        }

        private static void AfterUpdate()
        {
            try
            {
                _provider?.Update();
            }
            catch (Exception ex)
            {
                if (Interlocked.Exchange(ref _updateErrorLogged, 1) == 0)
                {
                    AsherLog.Error(
                        $"[SessionState] Sampling failed; game continues normally: {ex.Message}");
                }
            }
        }

        private static void AfterDispose()
        {
            Stop();
        }

        /// <summary>Stops sampling and unregisters the provider. Safe to call more than once.</summary>
        public static void Stop()
        {
            var provider = Interlocked.Exchange(ref _provider, null);
            if (provider != null)
            {
                provider.Stop();
                SessionStateHub.Unregister(provider);
                AsherLog.Info("[SessionState] Provider stopped");
            }

            var harmony = _harmony;
            var update = Interlocked.Exchange(ref _updateMethod, null);
            var dispose = Interlocked.Exchange(ref _disposeMethod, null);
            _harmony = null;

            if (harmony != null)
            {
                Unpatch(harmony, update, "Update");
                Unpatch(harmony, dispose, "Dispose");
            }
        }

        private static void Unpatch(Harmony harmony, MethodInfo? method, string label)
        {
            if (method == null)
                return;

            try
            {
                harmony.Unpatch(method, HarmonyPatchType.Postfix, harmony.Id);
                AsherLog.Info($"[SessionState] Hook removed: {label}");
            }
            catch (Exception ex)
            {
                AsherLog.Warning($"[SessionState] Could not remove {label} hook: {ex.Message}");
            }
        }

        private static Type? FindGame1Type()
        {
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
            var dust = assemblies.FirstOrDefault(a => a.GetName().Name == "DustAET")
                       ?? assemblies.FirstOrDefault(a => a.GetType("Dust.Game1", false) != null);

            return dust?.GetType("Dust.Game1", false);
        }
    }
}
