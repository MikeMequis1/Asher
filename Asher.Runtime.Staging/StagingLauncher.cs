using System;
using System.IO;
using System.Reflection;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Composition root used by Asher.Launcher. Reads the feature flag and the launch gate, and only
    /// when both allow it hands control to the in-process game entry point. Phase 3/4 keep the gate
    /// disabled, so preparation stops before any game code.
    /// </summary>
    public static class StagingLauncher
    {
        public static bool TryRun(string baseDirectory, string[] args, IGameEntryPoint entryPoint, out StagingLaunchResult result)
        {
            result = null;
            if (string.IsNullOrWhiteSpace(baseDirectory))
            {
                return false;
            }

            var configPath = Path.Combine(baseDirectory, "Asher", StagingOptions.FileName);
            var options = StagingOptions.Load(configPath, StagingOptions.DefaultStagingRoot());
            if (!options.Enabled)
            {
                return false;
            }

            var log = new StagingFileLog();
            try
            {
                var inspector = new WindowsPathInspector();
                var entryName = ResolveEntryName();
                var probe = new DustMutexProbe();
                var runner = new StagingRunner(
                    options,
                    baseDirectory,
                    entryName,
                    inspector,
                    probe,
                    new XnaStorageRedirector(new XnaStorageIdentity(), inspector, log),
                    new WriteGuardAudit(log),
                    log,
                    null,
                    null,
                    new WorkingCopyBuilder(inspector, log));

                var coordinator = new StagingLaunchCoordinator(
                    runner,
                    options,
                    probe,
                    entryPoint,
                    log);

                log.Info("[staging] feature flag enabled | config=" + configPath);
                log.Info("[staging] launch gate=" + (options.AllowRuntimeLaunch ? "enabled" : "disabled"));
                result = coordinator.Run(args);
                result.ShowUi = options.ShowUi;
                log.Info("[staging] result=" + result.Status + " | " + result.Message);

                var run = result.Run;
                if (run != null)
                {
                    log.Info("[staging] mutex=" + run.MutexState);
                    if (run.Layout != null)
                    {
                        log.Attach(Path.Combine(run.Layout.LogsPath, "staging.log"));
                        log.Info("[staging] session root=" + run.Layout.Root);
                        log.Info("[staging] game copy=" + run.Layout.GameCopyPath);
                        log.Info("[staging] saves root=" + run.Layout.SavesPath);
                        log.Info("[staging] manifest=" + run.Layout.ManifestPath);
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                log.Error("[staging] unhandled " + ex.GetType().Name + ": " + ex.Message);
                result = new StagingLaunchResult
                {
                    Status = StagingLaunchStatus.Failed,
                    Message = ex.GetType().Name + ": " + ex.Message,
                    ShowUi = options.ShowUi
                };
                return true;
            }
        }

        private static string ResolveEntryName()
        {
            try
            {
                var assembly = Assembly.GetEntryAssembly();
                if (assembly != null)
                {
                    var name = Path.GetFileNameWithoutExtension(assembly.Location);
                    if (!string.IsNullOrWhiteSpace(name)) return name;
                }
            }
            catch
            {
            }
            return "DustAET";
        }
    }
}
