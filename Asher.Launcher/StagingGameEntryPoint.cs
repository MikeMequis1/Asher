using Asher.Runtime;
using Asher.Runtime.Bootstrap;
using Asher.Runtime.Core;
using Asher.Runtime.Staging;
using System;
using System.IO;
using System.Reflection;

#nullable disable

namespace Asher.Launcher
{
    /// <summary>
    /// In-process game entry for staging. It loads and invokes the game inside the SAME process that
    /// installed the XNA redirect and the write guard, using the working copy as the game folder.
    ///
    /// This code is only reachable when Asher/staging.cfg has allow_runtime_launch=true. The
    /// Phase 3/4 validation keeps that gate disabled and never calls this method.
    /// </summary>
    internal sealed class StagingGameEntryPoint : IGameEntryPoint
    {
        public string Name
        {
            get { return "dust-in-process"; }
        }

        public GameEntryResult Run(StagingLaunchContext context)
        {
            var gameDir = context.WorkingCopyPath;
            var asherDir = Path.Combine(gameDir, "Asher");
            var modsDir = Path.Combine(asherDir, "Mods");
            var logsDir = Path.Combine(asherDir, "AsherLogs");
            var realExe = Path.Combine(gameDir, "DustAET.real.exe");

            if (!File.Exists(realExe))
            {
                return GameEntryResult.Fail("working copy is missing " + realExe);
            }

            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) => Resolve(asherDir, modsDir, args);

            RuntimeEntry.Init(new RuntimeContext(gameDir, modsDir, "staging", logsDir));
            try
            {
                var gameAssembly = Assembly.LoadFrom(realExe);
                AssemblyLoader.LoadAssembliesFrom(modsDir);
                PreInitBootstrap.ExecutePreInitModules();
                GameTitleBootstrap.Apply(gameAssembly);
                PatchModuleLoader.Load();

                var programType = gameAssembly.GetType("Dust.Program");
                if (programType == null)
                {
                    return GameEntryResult.Fail("Dust.Program not found in working copy assembly");
                }

                var mainMethod = programType.GetMethod(
                    "Main",
                    BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                if (mainMethod == null)
                {
                    return GameEntryResult.Fail("Dust.Program.Main not found");
                }

                TaskbarIcon.Apply(realExe);
                mainMethod.Invoke(null, new object[] { context.Arguments });
                return GameEntryResult.Ok("Dust.Program.Main returned");
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                return GameEntryResult.Fail(
                    ex.InnerException.GetType().Name + ": " + ex.InnerException.Message);
            }
            catch (Exception ex)
            {
                return GameEntryResult.Fail(ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                RuntimeEntry.Shutdown();
            }
        }

        private static Assembly Resolve(string asherDir, string modsDir, ResolveEventArgs args)
        {
            try
            {
                var name = new AssemblyName(args.Name).Name;
                var candidate = Path.Combine(asherDir, name + ".dll");
                if (File.Exists(candidate)) return Assembly.LoadFrom(candidate);
                var modCandidate = Path.Combine(modsDir, name + ".dll");
                if (File.Exists(modCandidate)) return Assembly.LoadFrom(modCandidate);
            }
            catch
            {
            }
            return null;
        }
    }
}

