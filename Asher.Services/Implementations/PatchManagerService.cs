using System.Reflection;
using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Modules;
using Asher.Services.Installations;
using Asher.Services.Interfaces;

namespace Asher.Services.Implementations
{
    public class PatchManagerService : IPatchManagerService
    {
        private const string AsherModAttributeFullName = "Asher.SDK.Patching.AsherModAttribute";

        private static readonly HashSet<string> AlwaysEnabledModFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            "Asher.Patching.FullscreenSwitch.dll",
            "Asher.Patching.SwitchLang.dll"
        };

        private static readonly HashSet<string> DependencyModFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            "Asher.Patching.SessionState.dll"
        };

        private const string RichPresenceModFile = "Asher.Patching.RichPresence.dll";

        private readonly IGameLaunchService _gameLaunchService;
        private readonly IRuntimeDeployment _deployment;

        public PatchManagerService(IGameLaunchService gameLaunchService, IRuntimeDeployment deployment)
        {
            _gameLaunchService = gameLaunchService;
            _deployment = deployment;
        }

        public Task<IReadOnlyList<ManagedModInfo>> GetModsAsync()
        {
            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder))
                return Task.FromResult<IReadOnlyList<ManagedModInfo>>(Array.Empty<ManagedModInfo>());

            var modsFolder = AsherPaths.GetModsFolderPath(gameFolder);
            var disabledFolder = AsherPaths.GetDisabledModsFolderPath(gameFolder);
            Directory.CreateDirectory(modsFolder);
            Directory.CreateDirectory(disabledFolder);
            EnsureManagedModState(modsFolder, disabledFolder);

            var mods = new List<ManagedModInfo>();

            foreach (var file in Directory.GetFiles(modsFolder, "*.dll"))
            {
                var fileName = Path.GetFileName(file);
                if (AlwaysEnabledModFiles.Contains(fileName))
                    continue;
                mods.Add(CreateModInfo(file, fileName, isEnabled: true, gameFolder));
            }

            foreach (var file in Directory.GetFiles(disabledFolder, "*.dll"))
            {
                var fileName = Path.GetFileName(file);
                if (AlwaysEnabledModFiles.Contains(fileName))
                    continue;
                mods.Add(CreateModInfo(file, fileName, isEnabled: false, gameFolder));
            }

            return Task.FromResult<IReadOnlyList<ManagedModInfo>>(mods.OrderBy(m => m.Name).ToList());
        }

        public Task<bool> SetModEnabledAsync(string modFileName, bool enabled)
        {
            if (string.IsNullOrWhiteSpace(modFileName) ||
                !string.Equals(modFileName, Path.GetFileName(modFileName), StringComparison.Ordinal))
            {
                return Task.FromResult(false);
            }

            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder))
                return Task.FromResult(false);

            var enabledPath = Path.Combine(AsherPaths.GetModsFolderPath(gameFolder), modFileName);
            var disabledPath = Path.Combine(AsherPaths.GetDisabledModsFolderPath(gameFolder), modFileName);

            try
            {
                var enabledExists = File.Exists(enabledPath);
                var disabledExists = File.Exists(disabledPath);

                if (!enabledExists && !disabledExists)
                    return Task.FromResult(false);

                if (enabledExists && disabledExists)
                    return Task.FromResult(false);

                if (AlwaysEnabledModFiles.Contains(modFileName) && !enabled)
                    return Task.FromResult(false);

                if (DependencyModFiles.Contains(modFileName) && !enabled &&
                    File.Exists(Path.Combine(AsherPaths.GetModsFolderPath(gameFolder), RichPresenceModFile)))
                {
                    return Task.FromResult(false);
                }

                if (enabled)
                {
                    if (enabledExists)
                        return Task.FromResult(true);

                    File.Move(disabledPath, enabledPath);
                }
                else
                {
                    if (disabledExists)
                        return Task.FromResult(true);

                    Directory.CreateDirectory(AsherPaths.GetDisabledModsFolderPath(gameFolder));
                    File.Move(enabledPath, disabledPath);
                }

                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        public Task<IReadOnlyList<OptInModuleStatus>> GetOptInModulesAsync()
        {
            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            var statuses = new List<OptInModuleStatus>();

            foreach (var module in OptInModuleCatalog.All)
            {
                var status = new OptInModuleStatus
                {
                    Id = module.Id,
                    FileName = module.FileName
                };

                var source = InstallPayloadLocator.FindPayloadFile(
                    InstallPayloadLocator.GetDefaultModsCandidates(gameFolder ?? string.Empty, _deployment),
                    module.FileName);
                status.Availability = DescribePayloadAvailability(source);

                if (!string.IsNullOrWhiteSpace(gameFolder))
                {
                    var enabledPath = Path.Combine(AsherPaths.GetModsFolderPath(gameFolder), module.FileName);
                    var disabledPath = Path.Combine(AsherPaths.GetDisabledModsFolderPath(gameFolder), module.FileName);
                    status.Enabled = File.Exists(enabledPath);
                    status.Installed = status.Enabled || File.Exists(disabledPath);
                }

                statuses.Add(status);
            }

            return Task.FromResult<IReadOnlyList<OptInModuleStatus>>(statuses);
        }

        /// <summary>
        /// Copies one known opt-in module from the payload into <c>Mods/disabled</c>. The caller only
        /// supplies the catalog id; source and destination are resolved here. An existing file is
        /// never overwritten, so a repair or update cannot silently replace a user's module.
        /// </summary>
        public Task<ModuleInstallResult> InstallOptInModuleAsync(string moduleId)
        {
            var module = OptInModuleCatalog.Find(moduleId);
            if (module == null)
                return Task.FromResult(ModuleInstallResult.Fail("unknown_module", "Unknown module id."));

            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder))
            {
                return Task.FromResult(ModuleInstallResult.Fail(
                    "no_active_installation",
                    "No active installation with Asher installed."));
            }

            var enabledPath = Path.Combine(AsherPaths.GetModsFolderPath(gameFolder), module.FileName);
            var disabledPath = Path.Combine(AsherPaths.GetDisabledModsFolderPath(gameFolder), module.FileName);
            if (File.Exists(enabledPath) || File.Exists(disabledPath))
                return Task.FromResult(ModuleInstallResult.Ok("already_installed"));

            var source = InstallPayloadLocator.FindPayloadFile(
                InstallPayloadLocator.GetDefaultModsCandidates(gameFolder, _deployment),
                module.FileName);
            if (source == null)
            {
                return Task.FromResult(ModuleInstallResult.Fail(
                    "payload_missing",
                    $"Payload does not contain {module.FileName}."));
            }

            if (DescribePayloadAvailability(source) != "available")
            {
                return Task.FromResult(ModuleInstallResult.Fail(
                    "payload_invalid",
                    $"Payload file is not a readable assembly: {module.FileName}."));
            }

            try
            {
                var root = Path.GetFullPath(gameFolder)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;
                var destination = Path.GetFullPath(disabledPath);
                if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                {
                    return Task.FromResult(ModuleInstallResult.Fail(
                        "destination_invalid",
                        "Module destination is outside the installation folder."));
                }

                Directory.CreateDirectory(AsherPaths.GetDisabledModsFolderPath(gameFolder));
                var temporary = destination + ".tmp-" + Guid.NewGuid().ToString("N");
                File.Copy(source, temporary, overwrite: false);
                try
                {
                    File.Move(temporary, destination);
                }
                catch (IOException) when (File.Exists(destination))
                {
                    // Another operation installed it between the check and the move.
                    TryDelete(temporary);
                    return Task.FromResult(ModuleInstallResult.Ok("already_installed"));
                }
                catch
                {
                    TryDelete(temporary);
                    throw;
                }

                return Task.FromResult(ModuleInstallResult.Ok("installed"));
            }
            catch (Exception ex)
            {
                return Task.FromResult(ModuleInstallResult.Fail("copy_failed", ex.Message));
            }
        }

        private static void EnsureManagedModState(string modsFolder, string disabledFolder)
        {
            foreach (var fileName in AlwaysEnabledModFiles)
                EnableFromDisabled(modsFolder, disabledFolder, fileName);

            // Rich Presence consumes SessionStateHub snapshots; keep its provider available while
            // Rich Presence itself is enabled.
            if (File.Exists(Path.Combine(modsFolder, RichPresenceModFile)))
            {
                foreach (var fileName in DependencyModFiles)
                    EnableFromDisabled(modsFolder, disabledFolder, fileName);
            }
        }

        private static void EnableFromDisabled(string modsFolder, string disabledFolder, string fileName)
        {
            var enabledPath = Path.Combine(modsFolder, fileName);
            var disabledPath = Path.Combine(disabledFolder, fileName);
            if (File.Exists(enabledPath) || !File.Exists(disabledPath))
                return;

            try
            {
                Directory.CreateDirectory(modsFolder);
                File.Move(disabledPath, enabledPath);
            }
            catch
            {
                // Locked/running game or permissions: retry on the next manager refresh.
            }
        }

        private static string DescribePayloadAvailability(string? path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return "missing";

            try
            {
                var info = new FileInfo(path);
                if (info.Length < 2)
                    return "invalid";

                using var stream = File.OpenRead(path);
                var header = new byte[2];
                var read = stream.Read(header, 0, header.Length);
                return read == 2 && header[0] == (byte)'M' && header[1] == (byte)'Z'
                    ? "available"
                    : "invalid";
            }
            catch
            {
                return "invalid";
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Best effort; a stale temp file must not turn a success into a failure.
            }
        }

        private static ManagedModInfo CreateModInfo(
            string assemblyPath,
            string fileName,
            bool isEnabled,
            string gameFolder)
        {
            var (name, description) = TryReadModMetadata(assemblyPath, gameFolder);

            return new ManagedModInfo
            {
                FileName = fileName,
                Name = string.IsNullOrWhiteSpace(name)
                    ? Path.GetFileNameWithoutExtension(fileName)
                    : name,
                Description = string.IsNullOrWhiteSpace(description)
                    ? "Custom mod assembly"
                    : description,
                IsEnabled = isEnabled
            };
        }

        /// <summary>
        /// Reads [assembly: AsherMod(...)] via MetadataLoadContext (no code execution).
        /// Falls back to AssemblyTitle / AssemblyDescription when the attribute is absent.
        /// </summary>
        private static (string? Name, string? Description) TryReadModMetadata(
            string assemblyPath,
            string gameFolder)
        {
            try
            {
                var resolverPaths = BuildResolverPaths(assemblyPath, gameFolder);
                var resolver = new PathAssemblyResolver(resolverPaths);

                using var context = new MetadataLoadContext(resolver);
                var assembly = context.LoadFromAssemblyPath(assemblyPath);

                string? name = null;
                string? description = null;

                foreach (var attribute in assembly.GetCustomAttributesData())
                {
                    var typeName = attribute.AttributeType.FullName;

                    if (string.Equals(typeName, AsherModAttributeFullName, StringComparison.Ordinal))
                    {
                        if (attribute.ConstructorArguments.Count >= 1)
                            name = attribute.ConstructorArguments[0].Value as string;

                        if (attribute.ConstructorArguments.Count >= 2)
                            description = attribute.ConstructorArguments[1].Value as string;

                        break;
                    }
                }

                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(description))
                {
                    foreach (var attribute in assembly.GetCustomAttributesData())
                    {
                        var typeName = attribute.AttributeType.FullName;
                        if (typeName == typeof(AssemblyTitleAttribute).FullName &&
                            attribute.ConstructorArguments.Count >= 1 &&
                            string.IsNullOrWhiteSpace(name))
                        {
                            name = attribute.ConstructorArguments[0].Value as string;
                        }
                        else if (typeName == typeof(AssemblyDescriptionAttribute).FullName &&
                                 attribute.ConstructorArguments.Count >= 1 &&
                                 string.IsNullOrWhiteSpace(description))
                        {
                            description = attribute.ConstructorArguments[0].Value as string;
                        }
                    }
                }

                return (name, description);
            }
            catch
            {
                return (null, null);
            }
        }

        private static IEnumerable<string> BuildResolverPaths(string assemblyPath, string gameFolder)
        {
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void AddIfExists(string? path)
            {
                if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
                    paths.Add(path);
            }

            AddIfExists(assemblyPath);

            var runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location);
            if (!string.IsNullOrWhiteSpace(runtimeDir) && Directory.Exists(runtimeDir))
            {
                foreach (var dll in Directory.EnumerateFiles(runtimeDir, "*.dll"))
                    paths.Add(dll);
            }

            // Asher.SDK.dll — needed to resolve AsherModAttribute type metadata
            AddIfExists(Path.Combine(AsherPaths.GetRuntimeFolderPath(gameFolder), "Asher.SDK.dll"));
            AddIfExists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Asher.SDK.dll"));
            AddIfExists(Path.Combine(
                AppDomain.CurrentDomain.BaseDirectory,
                AsherPaths.HostInstallPayloadFolderName,
                "Asher.SDK.dll"));

            var assemblyDir = Path.GetDirectoryName(assemblyPath);
            if (!string.IsNullOrWhiteSpace(assemblyDir))
            {
                AddIfExists(Path.Combine(assemblyDir, "Asher.SDK.dll"));
                AddIfExists(Path.Combine(assemblyDir, "0Harmony.dll"));
            }

            return paths;
        }
    }
}
