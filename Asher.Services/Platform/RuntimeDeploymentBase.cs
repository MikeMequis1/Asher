using Asher.Core;
using Asher.Services.Interfaces;
using System.Reflection;
using System.Reflection.Metadata;

namespace Asher.Services.Platform
{
    /// <summary>
    /// Shared runtime/mod deployment logic. Subclasses only supply the platform's file set
    /// (Linux additionally ships libasher_bootstrap.so), so the deployment rules are not
    /// duplicated.
    /// </summary>
    public abstract class RuntimeDeploymentBase : IRuntimeDeployment
    {
        public abstract IReadOnlyList<string> RequiredRuntimeFiles { get; }

        public abstract IReadOnlyList<string> ManagedRuntimeFiles { get; }

        public abstract IReadOnlyList<string> DefaultModFiles { get; }

        public abstract IReadOnlyList<string> DefaultModsSourceFolderNames { get; }

        /// <summary>Exact support files (native dependencies) copied next to the default mod DLLs.</summary>
        public virtual IReadOnlyList<string> DefaultModSupportFiles => Array.Empty<string>();

        /// <summary>
        /// Mods deployed into <c>Asher/Mods/disabled</c> so the manager lists them turned off.
        /// Used for gameplay changes that must not alter the vanilla game by default.
        /// </summary>
        public virtual IReadOnlyList<string> DefaultDisabledModFiles => Array.Empty<string>();

        public bool HasActiveRuntime(string gameFolderPath)
        {
            var asherFolder = AsherPaths.GetRuntimeFolderPath(gameFolderPath);
            if (!Directory.Exists(asherFolder))
                return false;

            return RequiredRuntimeFiles.Any(fileName =>
                File.Exists(Path.Combine(asherFolder, fileName)));
        }

        public bool HasManagedRuntime(string gameFolderPath)
        {
            var asherFolder = AsherPaths.GetRuntimeFolderPath(gameFolderPath);
            if (!Directory.Exists(asherFolder))
                return false;

            return ManagedRuntimeFiles.Any(fileName =>
                File.Exists(Path.Combine(asherFolder, fileName)));
        }

        /// <summary>
        /// Files that prove a usable installation. Windows keeps the pre-staging/notices core set
        /// so installations created by older Asher versions remain usable, while still requiring
        /// every core managed file (not the old "any file" check).
        /// </summary>
        protected virtual IReadOnlyList<string> InstallationDetectionFiles => RequiredRuntimeFiles;

        public virtual bool IsRuntimeInstalled(string gameFolderPath)
        {
            var asherFolder = AsherPaths.GetRuntimeFolderPath(gameFolderPath);
            if (!Directory.Exists(asherFolder))
                return false;

            return InstallationDetectionFiles.All(fileName =>
                File.Exists(Path.Combine(asherFolder, fileName)));
        }

        public virtual void DeployRuntimeFiles(string gameFolderPath, string sourceFolder)
        {
            var asherFolder = AsherPaths.GetRuntimeFolderPath(gameFolderPath);
            Directory.CreateDirectory(asherFolder);

            foreach (var fileName in RequiredRuntimeFiles)
            {
                var sourcePath = Path.Combine(sourceFolder, fileName);
                var destPath = Path.Combine(asherFolder, fileName);

                if (!File.Exists(sourcePath))
                    throw new FileNotFoundException($"Arquivo necessário não encontrado: {fileName}", sourcePath);

                File.Copy(sourcePath, destPath, overwrite: true);
            }

            ValidateHarmonyAssembly(Path.Combine(asherFolder, "0Harmony.dll"));
        }

        public int DeployDefaultMods(string gameFolderPath, IEnumerable<string> defaultModsSourceCandidates)
        {
            var modsFolder = AsherPaths.GetModsFolderPath(gameFolderPath);
            Directory.CreateDirectory(modsFolder);

            var disabledModsFolder = AsherPaths.GetDisabledModsFolderPath(gameFolderPath);

            var copied = 0;
            foreach (var sourceFolder in defaultModsSourceCandidates)
            {
                if (!Directory.Exists(sourceFolder))
                    continue;

                copied += CopyMods(sourceFolder, modsFolder, DefaultModFiles);
                copied += CopyDisabledMods(sourceFolder, modsFolder, disabledModsFolder);
                copied += CopySupportFiles(sourceFolder, modsFolder);

                if (copied > 0)
                    return copied;
            }

            return copied;
        }

        private static int CopyMods(string sourceFolder, string destinationFolder, IReadOnlyList<string> fileNames)
        {
            var copied = 0;
            foreach (var fileName in fileNames)
            {
                var sourcePath = Path.Combine(sourceFolder, fileName);
                if (!File.Exists(sourcePath))
                    continue;

                Directory.CreateDirectory(destinationFolder);
                File.Copy(sourcePath, Path.Combine(destinationFolder, fileName), overwrite: true);
                copied++;
            }

            return copied;
        }

        /// <summary>
        /// Disabled mods are not re-staged when the user already enabled them (file in Mods/),
        /// otherwise both copies would exist and the manager toggle would refuse the move.
        /// </summary>
        private int CopyDisabledMods(string sourceFolder, string modsFolder, string disabledModsFolder)
        {
            var copied = 0;
            foreach (var fileName in DefaultDisabledModFiles)
            {
                if (File.Exists(Path.Combine(modsFolder, fileName)))
                    continue;

                var sourcePath = Path.Combine(sourceFolder, fileName);
                if (!File.Exists(sourcePath))
                    continue;

                Directory.CreateDirectory(disabledModsFolder);
                File.Copy(sourcePath, Path.Combine(disabledModsFolder, fileName), overwrite: true);
                copied++;
            }

            return copied;
        }

        /// <summary>
        /// Copies only explicitly listed support files (native dependencies). User-owned files such
        /// as audio.json are never overwritten by this path.
        /// </summary>
        private int CopySupportFiles(string sourceFolder, string modsFolder)
        {
            var copied = 0;
            foreach (var relative in DefaultModSupportFiles)
            {
                if (string.IsNullOrWhiteSpace(relative))
                    continue;
                var source = Path.Combine(sourceFolder, relative);
                if (!File.Exists(source))
                    continue;
                var target = Path.Combine(modsFolder, relative);
                var targetDirectory = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(targetDirectory))
                    Directory.CreateDirectory(targetDirectory);
                File.Copy(source, target, overwrite: true);
                copied++;
            }
            return copied;
        }

        public void CleanRuntimeFiles(string gameFolderPath)
        {
            var asherFolder = AsherPaths.GetRuntimeFolderPath(gameFolderPath);
            if (!Directory.Exists(asherFolder))
                return;

            foreach (var file in Directory.GetFiles(asherFolder))
            {
                try
                {
                    File.Delete(file);
                }
                catch
                {
                    // Best effort — locked files must not abort uninstall.
                }
            }

            foreach (var directory in Directory.GetDirectories(asherFolder))
            {
                var directoryName = Path.GetFileName(directory);
                if (ShouldPreserveAsherSubfolder(directoryName))
                    continue;

                try
                {
                    Directory.Delete(directory, true);
                }
                catch
                {
                    // Best effort — e.g. file locks under Mods/.
                }
            }

            // Legacy WPF layout (game/Asher.App).
            var legacyManagerPath = Path.Combine(gameFolderPath, AsherPaths.ManagerFolderName);
            if (Directory.Exists(legacyManagerPath))
            {
                try
                {
                    Directory.Delete(legacyManagerPath, true);
                }
                catch
                {
                    // Ignore — may be locked or absent after migration.
                }
            }
        }

        /// <summary>
        /// Subfolders kept across UI uninstall (backup for safety, logs for diagnostics).
        /// The manager UI is Distribution-only — do not keep Asher.App.
        /// </summary>
        private static bool ShouldPreserveAsherSubfolder(string directoryName) =>
            directoryName.Equals(AsherPaths.BackupFolderName, StringComparison.OrdinalIgnoreCase)
            || directoryName.Equals(AsherPaths.LogsFolderName, StringComparison.OrdinalIgnoreCase);

        private static void ValidateHarmonyAssembly(string harmonyPath)
        {
            try
            {
                using var stream = File.OpenRead(harmonyPath);
                using var peReader = new System.Reflection.PortableExecutable.PEReader(stream);
                if (!peReader.HasMetadata)
                    return;

                var metadata = peReader.GetMetadataReader();
                foreach (var handle in metadata.AssemblyReferences)
                {
                    var reference = metadata.GetAssemblyReference(handle);
                    var name = metadata.GetString(reference.Name);
                    if (name == "System.Runtime" && reference.Version.Major >= 5)
                    {
                        throw new InvalidOperationException(
                            "0Harmony.dll incompatível: foi copiada de um target .NET moderno (net8/net10). " +
                            "Use a versão net472 de packages\\Lib.Harmony.2.4.2\\lib\\net472.");
                    }
                }
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch
            {
                // Best-effort validation only.
            }
        }
    }
}
