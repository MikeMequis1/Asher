using Asher.Runtime.Bootstrap;
using Asher.Runtime.Core;
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace Asher.Runtime
{
    /// <summary>
    /// Native-facing entry point for the Linux Dust process.
    ///
    /// It initializes the real Asher runtime and then runs the same generic bootstrap sequence as
    /// the Windows launcher: load mod assemblies, run PreInit modules, apply patch modules through
    /// Harmony. Patch implementations remain in their own Asher.Patching.* assemblies; this type
    /// contains no patch-specific logic.
    /// </summary>
    public static class RuntimeBootstrap
    {
        public static void Initialize()
        {
            string gamePath = AppDomain.CurrentDomain.BaseDirectory;

            string asherHome = Environment.GetEnvironmentVariable("ASHER_HOME");
            if (string.IsNullOrEmpty(asherHome))
                asherHome = Path.Combine(gamePath, "Asher");

            string modsPath = Environment.GetEnvironmentVariable("ASHER_MODS_PATH");
            if (string.IsNullOrEmpty(modsPath))
                modsPath = Path.Combine(asherHome, "Mods");

            string logPath = Environment.GetEnvironmentVariable("ASHER_LOG_PATH");
            if (string.IsNullOrEmpty(logPath))
                logPath = Path.Combine(asherHome, "AsherLogs");

            string profileName = Environment.GetEnvironmentVariable("ASHER_PROFILE");
            if (string.IsNullOrEmpty(profileName))
                profileName = "default";

            var context = new RuntimeContext(gamePath, modsPath, profileName, logPath);

            RuntimeEntry.Init(context);
            Console.WriteLine("[Asher] Runtime initialized");

            // Linux attaches from a native thread while Dust is starting. Applying Harmony before
            // the game assembly exists silently skips game-type patches, so wait for it first.
            var gameAssembly = WaitForGameAssembly();
            if (gameAssembly == null)
            {
                throw new InvalidOperationException(
                    "Timed out waiting for the DustAET game assembly before applying patches.");
            }

            Console.WriteLine("[Asher] Game assembly ready: " + gameAssembly.GetName().Name);

            AssemblyLoader.LoadAssembliesFrom(context.ModsPath);
            PreInitBootstrap.ExecutePreInitModules();
            PatchModuleLoader.Load();

            Console.WriteLine("[Asher] Bootstrap completed");
        }

        private static Assembly? WaitForGameAssembly()
        {
            var timeoutValue = Environment.GetEnvironmentVariable("ASHER_BOOTSTRAP_GAME_TIMEOUT_MS");
            if (!int.TryParse(timeoutValue, out var timeoutMs) || timeoutMs <= 0)
                timeoutMs = 60000;

            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.ElapsedMilliseconds < timeoutMs)
            {
                var gameAssembly = AppDomain.CurrentDomain.GetAssemblies()
                    .FirstOrDefault(assembly =>
                        string.Equals(assembly.GetName().Name, "DustAET", StringComparison.OrdinalIgnoreCase));
                if (gameAssembly != null)
                    return gameAssembly;

                Thread.Sleep(50);
            }

            return null;
        }
    }
}
