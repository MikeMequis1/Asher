using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Complementary audit-mode write guard. Every decision is logged and writes outside the
    /// allowlist are blocked. Coverage is intentionally partial; see the report for the overloads
    /// that remain unpatched.
    /// </summary>
    public sealed class WriteGuardAudit : IWriteGuard
    {
        private static readonly object Sync = new object();
        private static WriteGuardPolicy _policy;
        private static IStagingLog _log;
        private static string _logPath;

        private Harmony _harmony;
        private string _harmonyId;

        public WriteGuardAudit(IStagingLog log)
        {
            _log = log ?? new NullStagingLog();
        }

        public bool IsInstalled
        {
            get { return _harmony != null; }
        }

        public WriteGuardMode Mode
        {
            get { return WriteGuardMode.AuditAndBlock; }
        }

        public StagingOperationResult Install(IReadOnlyList<string> allowRoots, string logPath)
        {
            if (IsInstalled)
            {
                return StagingOperationResult.Fail("write guard already installed");
            }

            if (allowRoots == null || allowRoots.Count == 0)
            {
                return StagingOperationResult.Fail("empty allowlist");
            }

            lock (Sync)
            {
                _policy = new WriteGuardPolicy(allowRoots);
                _logPath = logPath;
            }

            try
            {
                _harmonyId = "asher.staging.guard." + Guid.NewGuid().ToString("N");
                _harmony = new Harmony(_harmonyId);
                PatchAll(_harmony);
                Log("mode=audit-block allow_roots=" + string.Join("|", _policy.AllowRoots));
                return StagingOperationResult.Ok("audit-block");
            }
            catch (Exception ex)
            {
                Uninstall();
                return StagingOperationResult.Fail(ex.GetType().Name + ": " + ex.Message);
            }
        }

        public void Uninstall()
        {
            if (_harmony != null)
            {
                try
                {
                    _harmony.UnpatchAll(_harmonyId);
                }
                catch (Exception ex)
                {
                    Log("uninstall failed: " + ex.Message);
                }
            }

            _harmony = null;
            lock (Sync)
            {
                _policy = null;
            }
        }

        private static void PatchAll(Harmony harmony)
        {
            Patch(harmony, typeof(File), "Create", new[] { typeof(string) }, "PrefixCreate");
            Patch(harmony, typeof(File), "OpenWrite", new[] { typeof(string) }, "PrefixOpenWrite");
            Patch(harmony, typeof(File), "WriteAllBytes", new[] { typeof(string), typeof(byte[]) }, "PrefixWriteAllBytes");
            Patch(harmony, typeof(File), "WriteAllText", new[] { typeof(string), typeof(string) }, "PrefixWriteAllText");
            Patch(harmony, typeof(Directory), "CreateDirectory", new[] { typeof(string) }, "PrefixDirectoryCreate");
            Patch(harmony, typeof(Directory), "Delete", new[] { typeof(string) }, "PrefixDirectoryDelete");
            Patch(harmony, typeof(File), "Delete", new[] { typeof(string) }, "PrefixFileDelete");
            Patch(harmony, typeof(File), "Copy", new[] { typeof(string), typeof(string) }, "PrefixFileCopy");
            Patch(harmony, typeof(File), "Move", new[] { typeof(string), typeof(string) }, "PrefixFileMove");
            Patch(harmony, typeof(Directory), "Move", new[] { typeof(string), typeof(string) }, "PrefixDirectoryMove");
            PatchType(harmony, typeof(FileStream), new[] { typeof(string), typeof(FileMode) }, "PrefixFileStream");
        }

        private static void Patch(Harmony harmony, Type type, string name, Type[] parameters, string prefix)
        {
            var flags = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var target = type.GetMethod(name, flags, null, parameters, null);
            if (target == null)
            {
                throw new MissingMethodException(type.FullName + "." + name);
            }

            harmony.Patch(
                target,
                prefix: new HarmonyMethod(typeof(WriteGuardAudit).GetMethod(
                    prefix,
                    BindingFlags.Static | BindingFlags.NonPublic)));
        }

        private static void PatchType(Harmony harmony, Type type, Type[] parameters, string prefix)
        {
            var target = type.GetConstructor(parameters);
            if (target == null)
            {
                throw new MissingMethodException(type.FullName + "..ctor");
            }

            harmony.Patch(
                target,
                prefix: new HarmonyMethod(typeof(WriteGuardAudit).GetMethod(
                    prefix,
                    BindingFlags.Static | BindingFlags.NonPublic)));
        }

        private static void Guard(string operation, params string[] paths)
        {
            WriteGuardPolicy policy;
            lock (Sync)
            {
                policy = _policy;
            }

            foreach (var path in paths)
            {
                string canonical;
                GuardDecision decision;
                try
                {
                    canonical = StagingPaths.Normalize(path);
                    decision = policy == null ? GuardDecision.Blocked : policy.Classify(canonical);
                }
                catch (StagingPathException)
                {
                    canonical = "<unresolvable>";
                    decision = GuardDecision.Blocked;
                }

                Log((decision == GuardDecision.Allowed ? "ALLOW " : "BLOCK ") + operation + " " + canonical);
                if (decision != GuardDecision.Allowed)
                {
                    throw new UnauthorizedAccessException(
                        "write outside the staging allowlist (" + operation + "): " + canonical);
                }
            }
        }

        private static void Log(string message)
        {
            try
            {
                var logger = _log;
                if (logger != null)
                {
                    logger.Info("[writeguard] " + message);
                }

                var path = _logPath;
                if (!string.IsNullOrEmpty(path))
                {
                    // AppendAllText is intentionally not patched: the guard must never recurse.
                    File.AppendAllText(path, message + "\n");
                }
            }
            catch
            {
            }
        }

        private static void PrefixCreate(string path) { Guard("File.Create", path); }
        private static void PrefixOpenWrite(string path) { Guard("File.OpenWrite", path); }
        private static void PrefixWriteAllBytes(string path, byte[] bytes) { Guard("File.WriteAllBytes", path); }
        private static void PrefixWriteAllText(string path, string contents) { Guard("File.WriteAllText", path); }
        private static void PrefixDirectoryCreate(string path) { Guard("Directory.CreateDirectory", path); }
        private static void PrefixDirectoryDelete(string path) { Guard("Directory.Delete", path); }
        private static void PrefixFileDelete(string path) { Guard("File.Delete", path); }
        private static void PrefixFileCopy(string sourceFileName, string destFileName) { Guard("File.Copy", destFileName); }
        private static void PrefixFileMove(string sourceFileName, string destFileName) { Guard("File.Move", sourceFileName, destFileName); }
        private static void PrefixDirectoryMove(string sourceDirName, string destDirName) { Guard("Directory.Move", sourceDirName, destDirName); }
        private static void PrefixFileStream(string path) { Guard("FileStream.ctor(string,FileMode)", path); }
    }
}

