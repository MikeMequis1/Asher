using System;
using System.IO;
using System.Reflection;
using HarmonyLib;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Expected identity of the XNA storage assembly and of the exact method build validated in
    /// Phase 1. A different build is rejected explicitly instead of being patched blindly.
    /// </summary>
    public sealed class XnaStorageIdentity
    {
        public const string ExpectedAssemblyName = "Microsoft.Xna.Framework.Storage";
        public const string ExpectedPublicKeyToken = "842cf8be1de50553";

        public XnaStorageIdentity()
        {
            AssemblyName = ExpectedAssemblyName;
            Version = new Version(4, 0, 0, 0);
            PublicKeyToken = ExpectedPublicKeyToken;
            Mvid = Guid.Parse("8bd7fe92-8a4c-40ff-bf18-13bcd97c545d");
            SufficientlyQualifiedName =
                "Microsoft.Xna.Framework.Storage, Version=4.0.0.0, Culture=neutral, PublicKeyToken=842cf8be1de50553";
        }

        public string AssemblyName { get; set; }
        public Version Version { get; set; }
        public string PublicKeyToken { get; set; }
        public Guid Mvid { get; set; }
        public string SufficientlyQualifiedName { get; set; }

        public string Validate(Assembly assembly)
        {
            if (assembly == null) return "assembly is null";

            var actual = assembly.GetName();
            if (!string.Equals(actual.Name, AssemblyName, StringComparison.Ordinal))
            {
                return "assembly name mismatch: " + actual.Name;
            }
            if (actual.Version != Version)
            {
                return "assembly version mismatch: " + actual.Version;
            }
            var token = actual.GetPublicKeyToken();
            var tokenText = token == null ? string.Empty : ToHex(token);
            if (!string.Equals(tokenText, PublicKeyToken, StringComparison.OrdinalIgnoreCase))
            {
                return "public key token mismatch: " + tokenText;
            }

            var mvid = assembly.ManifestModule.ModuleVersionId;
            if (mvid != Mvid)
            {
                return "module version id mismatch: " + mvid + " (expected " + Mvid + ")";
            }

            return null;
        }

        private static string ToHex(byte[] bytes)
        {
            var builder = new System.Text.StringBuilder(bytes.Length * 2);
            foreach (var value in bytes) builder.Append(value.ToString("x2"));
            return builder.ToString();
        }
    }

    /// <summary>
    /// Harmony-based redirector for the XNA storage container root, resolved by reflection so this
    /// project needs no compile-time XNA reference.
    /// </summary>
    public sealed class XnaStorageRedirector : IStorageRedirector
    {
        private const string ContainerTypeName = "Microsoft.Xna.Framework.Storage.StorageContainer";
        private const string DeviceTypeName = "Microsoft.Xna.Framework.Storage.StorageDevice";
        private const string PlayerTypeName = "Microsoft.Xna.Framework.PlayerIndex";
        private const string ProbeDisplayName = "AsherStagingProbe";

        private static readonly object Sync = new object();
        private static string _activeSavesRoot;

        private readonly XnaStorageIdentity _identity;
        private readonly IStagingLog _log;
        private readonly IPathInspector _inspector;
        private Harmony _harmony;
        private string _harmonyId;
        private MethodInfo _resolutionMethod;
        private Type _deviceType;
        private Type _playerType;
        private object _playerOne;

        public XnaStorageRedirector(XnaStorageIdentity identity, IPathInspector inspector, IStagingLog log)
        {
            _identity = identity ?? new XnaStorageIdentity();
            _inspector = inspector ?? new WindowsPathInspector();
            _log = log ?? new NullStagingLog();
        }

        public bool IsInstalled
        {
            get { return _harmony != null; }
        }

        public StagingOperationResult Install(string stagingSavesRoot)
        {
            if (IsInstalled)
            {
                return StagingOperationResult.Fail("hook already installed");
            }

            try
            {
                var root = StagingPaths.RequireAbsolute(stagingSavesRoot, "staging saves root");

                Assembly assembly;
                try
                {
                    assembly = Assembly.Load(_identity.SufficientlyQualifiedName);
                }
                catch (Exception ex)
                {
                    return StagingOperationResult.Fail(
                        "XNA storage assembly could not be loaded: " + ex.GetType().Name);
                }

                var identityError = _identity.Validate(assembly);
                if (identityError != null)
                {
                    return StagingOperationResult.Fail("XNA storage identity rejected: " + identityError);
                }

                var containerType = assembly.GetType(ContainerTypeName, false);
                _deviceType = assembly.GetType(DeviceTypeName, false);
                if (containerType == null || _deviceType == null)
                {
                    return StagingOperationResult.Fail("XNA storage types not found");
                }

                // PlayerIndex lives in Microsoft.Xna.Framework, so it is taken from the method
                // signature instead of being resolved from the storage assembly.
                var flags = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
                MethodInfo resolution = null;
                foreach (var candidate in containerType.GetMethods(flags))
                {
                    if (candidate.Name != "GetDirectoryForContainer") continue;
                    var parameters = candidate.GetParameters();
                    if (parameters.Length != 3) continue;
                    if (parameters[1].ParameterType != typeof(string)) continue;
                    if (parameters[0].ParameterType != _deviceType) continue;
                    if (parameters[2].ParameterType.Name != "PlayerIndex") continue;
                    resolution = candidate;
                    _playerType = parameters[2].ParameterType;
                    break;
                }

                if (resolution == null || _playerType == null)
                {
                    return StagingOperationResult.Fail("GetDirectoryForContainer signature not found");
                }

                _resolutionMethod = resolution;
                _playerOne = Enum.Parse(_playerType, "One");

                lock (Sync)
                {
                    _activeSavesRoot = root;
                }

                _harmonyId = "asher.staging.xna." + Guid.NewGuid().ToString("N");
                _harmony = new Harmony(_harmonyId);
                _harmony.Patch(
                    _resolutionMethod,
                    postfix: new HarmonyMethod(typeof(XnaStorageRedirector).GetMethod(
                        "RedirectPostfix",
                        BindingFlags.Static | BindingFlags.NonPublic)));

                _log.Info("[staging] XNA redirect installed | root=" + root);
                return StagingOperationResult.Ok("installed");
            }
            catch (Exception ex)
            {
                Uninstall();
                return StagingOperationResult.Fail(ex.GetType().Name + ": " + ex.Message);
            }
        }

        public StorageProbeResult Probe(string stagingSavesRoot)
        {
            if (!IsInstalled)
            {
                return new StorageProbeResult(false, string.Empty, "hook not installed");
            }

            try
            {
                var root = StagingPaths.Normalize(stagingSavesRoot);
                var begin = _deviceType.GetMethod(
                    "BeginShowSelector",
                    new[] { _playerType, typeof(AsyncCallback), typeof(object) });
                if (begin == null)
                {
                    return new StorageProbeResult(false, string.Empty, "BeginShowSelector not found");
                }

                var asyncResult = begin.Invoke(null, new[] { _playerOne, null, null });
                var end = _deviceType.GetMethod("EndShowSelector", new[] { typeof(IAsyncResult) });
                if (end == null)
                {
                    return new StorageProbeResult(false, string.Empty, "EndShowSelector not found");
                }

                var device = end.Invoke(null, new[] { asyncResult });
                var resolved = (DirectoryInfo)_resolutionMethod.Invoke(
                    null,
                    new[] { device, ProbeDisplayName, _playerOne });

                // The probe must stay I/O free: the postfix only rewrites the in-memory path.
                if (!StagingPaths.IsUnder(root, resolved.FullName))
                {
                    return new StorageProbeResult(false, resolved.FullName, "probe resolved outside staging");
                }

                StagingPaths.RequireNoReparsePoints(_inspector, resolved.FullName, "probe path");
                _log.Info("[staging] probe ok | " + resolved.FullName);
                return new StorageProbeResult(true, resolved.FullName, "ok");
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                return new StorageProbeResult(false, string.Empty, inner.GetType().Name + ": " + inner.Message);
            }
        }

        public void Uninstall()
        {
            lock (Sync)
            {
                _activeSavesRoot = null;
            }

            if (_harmony != null)
            {
                try
                {
                    _harmony.UnpatchAll(_harmonyId);
                }
                catch (Exception ex)
                {
                    _log.Warn("[staging] hook uninstall failed: " + ex.Message);
                }
            }

            _harmony = null;
            _resolutionMethod = null;
            _log.Info("[staging] XNA redirect removed");
        }

        private static void RedirectPostfix(ref DirectoryInfo __result)
        {
            string root;
            lock (Sync)
            {
                root = _activeSavesRoot;
            }
            if (string.IsNullOrEmpty(root))
            {
                throw new InvalidOperationException("staging root is not active");
            }

            var deviceRoot = Environment.GetFolderPath(Environment.SpecialFolder.Personal);
            var full = __result == null ? string.Empty : __result.FullName;
            if (!StagingPaths.IsUnder(deviceRoot, full))
            {
                // No silent fallback to the original path.
                throw new InvalidOperationException("resolved path is outside the personal folder: " + full);
            }

            var relative = StagingPaths.GetRelative(deviceRoot, full);
            var mapped = StagingPaths.CombineUnder(root, relative);
            __result = new DirectoryInfo(mapped);
        }
    }
}
