using Asher.SDK.Logging;
using Asher.SDK.Patching.Core;
using Asher.SDK.Session;
using HarmonyLib;
using System;
using System.Linq;
using System.Reflection;

namespace Asher.Patching.RichPresence
{
    /// <summary>
    /// Independent in-game consumer of SessionStateHub. It never reads game objects and never
    /// exposes Discord types to the provider.
    /// </summary>
    public sealed class RichPresenceModule : BaseAsherPatchModule
    {
        private const BindingFlags InstanceFlags =
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly object Sync = new object();
        private static PresenceModuleRunner? _runner;
        private static bool _applied;
        private static Harmony? _disposeHarmony;

        public override void Apply(Harmony harmony)
        {
            lock (Sync)
            {
                if (_applied)
                {
                    AsherLog.Warning("[RichPresence] Already applied; skipping");
                    return;
                }

                _applied = true;

                if (Environment.OSVersion.Platform != PlatformID.Win32NT)
                {
                    AsherLog.Info("[RichPresence] Discord IPC is Windows-only; module idle");
                    return;
                }

                var runner = new PresenceModuleRunner(
                    config => new PresenceService(
                        ReadSnapshot,
                        new DiscordIpcTransport(log: message => AsherLog.Info(message)),
                        new PresenceComposer(),
                        config.Language,
                        TimeSpan.FromSeconds(1),
                        message => AsherLog.Info(message),
                        enabled: config.Enabled,
                        options: config.ToOptions()),
                    () => PresenceConfigJson.Load(AppDomain.CurrentDomain.BaseDirectory),
                    message => AsherLog.Info(message));

                _runner = runner;
                runner.Start();

                TryPatchDispose();
                AsherLog.Info("[RichPresence] Module started");
            }
        }

        private static SessionSnapshot? ReadSnapshot()
        {
            return SessionStateHub.TryGetSnapshot(out var snapshot) ? snapshot : null;
        }

        private static void TryPatchDispose()
        {
            try
            {
                var game1 = AppDomain.CurrentDomain.GetAssemblies()
                    .SelectMany(assembly =>
                    {
                        try { return assembly.GetTypes(); }
                        catch { return Array.Empty<Type>(); }
                    })
                    .FirstOrDefault(type => type.FullName == "Dust.Game1");

                var dispose = FindDisposeMethod(game1);

                if (dispose == null)
                    return;

                _disposeHarmony = new Harmony("com.asher.richpresence");
                _disposeHarmony.Patch(
                    dispose,
                    postfix: new HarmonyMethod(
                        typeof(RichPresenceModule),
                        nameof(AfterDispose)));

                AsherLog.Info("[RichPresence] Dispose hook installed");
            }
            catch (Exception ex)
            {
                AsherLog.Warning("[RichPresence] Dispose hook not installed: " + ex.Message);
            }
        }

        private static void AfterDispose()
        {
            Stop();
        }

        private static MethodInfo? FindDisposeMethod(Type? game1)
        {
            if (game1 == null)
                return null;

            var method = game1.GetMethod(
                "Dispose",
                InstanceFlags,
                binder: null,
                types: Type.EmptyTypes,
                modifiers: null);

            if (method == null)
                return null;

            var declaringType = method.DeclaringType;
            if (declaringType == null || declaringType == game1)
                return method;

            return declaringType.GetMethod(
                       "Dispose",
                       InstanceFlags | BindingFlags.DeclaredOnly,
                       binder: null,
                       types: Type.EmptyTypes,
                       modifiers: null)
                   ?? method;
        }

        public static void Stop()
        {
            lock (Sync)
            {
                if (!_applied)
                    return;

                _applied = false;
                var runner = _runner;
                _runner = null;
                runner?.Stop();

                AsherLog.Info("[RichPresence] Module stopped");
            }
        }
    }
}
