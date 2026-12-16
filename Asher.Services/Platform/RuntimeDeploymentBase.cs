using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Text.Json;
using Asher.Core;
using Asher.Services.ContentPatcher;
using Asher.Services.Interfaces;

namespace Asher.Services.Platform
{
    /// <summary>
    /// Shared runtime/mod deployment logic. Subclasses only supply the platform's file set
    /// (Linux additionally ships libasher_bootstrap.so), so the deployment rules are not
    /// duplicated.
    /// </summary>
    public abstract class RuntimeDeploymentBase : IRuntimeDeployment
    {
        public const string OwnedFilesManifestName = "install-files.json";
        private static readonly JsonSerializerOptions ManifestJsonOptions = new() { WriteIndented = true };

        private sealed class OwnedFilesManifest
        {
            public int SchemaVersion { get; set; } = 1;
            public Dictionary<string, string> Files { get; set; } =
                new(StringComparer.OrdinalIgnoreCase);
        }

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

        protected virtual void BeforeDeployDefaultMods(string gameFolderPath) { }

        protected virtual void AfterDeployDefaultMods(string gameFolderPath) { }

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
                RecordOwnedFile(gameFolderPath, destPath);
            }

            ValidateHarmonyAssembly(Path.Combine(asherFolder, "0Harmony.dll"));
        }

        public int DeployDefaultMods(string gameFolderPath, IEnumerable<string> defaultModsSourceCandidates)
        {
            BeforeDeployDefaultMods(gameFolderPath);
            var modsFolder = AsherPaths.GetModsFolderPath(gameFolderPath);
            Directory.CreateDirectory(modsFolder);

            var disabledModsFolder = AsherPaths.GetDisabledModsFolderPath(gameFolderPath);

            var copied = 0;
            foreach (var sourceFolder in defaultModsSourceCandidates)
            {
                if (!Directory.Exists(sourceFolder))
                    continue;

                copied += CopyMods(gameFolderPath, sourceFolder, modsFolder, disabledModsFolder, DefaultModFiles);
                copied += CopyDisabledMods(gameFolderPath, sourceFolder, modsFolder, disabledModsFolder, DefaultDisabledModFiles);
                copied += CopySupportFiles(gameFolderPath, sourceFolder, modsFolder);

                if (copied > 0)
                {
                    AfterDeployDefaultMods(gameFolderPath);
                    return copied;
                }
            }

            return copied;
        }

        private static int CopyMods(
            string gameFolderPath,
            string sourceFolder,
            string modsFolder,
            string disabledModsFolder,
            IReadOnlyList<string> fileNames)
        {
            var copied = 0;
            foreach (var fileName in fileNames)
            {
                var disabledPath = Path.Combine(disabledModsFolder, fileName);
                if (File.Exists(disabledPath))
                {
                    // Preserve a user-disabled default mod; if a legacy deploy left both copies,
                    // keep the enabled copy the manager/game currently sees.
                    if (File.Exists(Path.Combine(modsFolder, fileName)))
                        TryDelete(disabledPath);
                    continue;
                }

                var sourcePath = Path.Combine(sourceFolder, fileName);
                if (!File.Exists(sourcePath))
                    continue;

                Directory.CreateDirectory(modsFolder);
                var destinationPath = Path.Combine(modsFolder, fileName);
                File.Copy(sourcePath, destinationPath, overwrite: true);
                RecordOwnedFile(gameFolderPath, destinationPath);
                copied++;
            }

            return copied;
        }

        /// <summary>
        /// Disabled mods are not re-staged when the user already enabled them (file in Mods/),
        /// otherwise both copies would exist and the manager toggle would refuse the move.
        /// </summary>
        private int CopyDisabledMods(
            string gameFolderPath,
            string sourceFolder,
            string modsFolder,
            string disabledModsFolder,
            IReadOnlyList<string> fileNames)
        {
            var copied = 0;
            foreach (var fileName in fileNames)
            {
                if (File.Exists(Path.Combine(modsFolder, fileName)))
                {
                    // Clean a legacy duplicate while preserving the enabled copy the game loads.
                    TryDelete(Path.Combine(disabledModsFolder, fileName));
                    continue;
                }

                var sourcePath = Path.Combine(sourceFolder, fileName);
                if (!File.Exists(sourcePath))
                    continue;

                Directory.CreateDirectory(disabledModsFolder);
                var destinationPath = Path.Combine(disabledModsFolder, fileName);
                File.Copy(sourcePath, destinationPath, overwrite: true);
                RecordOwnedFile(gameFolderPath, destinationPath);
                copied++;
            }

            return copied;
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
                // Locked/running game or permissions: retried on the next deployment.
            }
        }

        /// <summary>
        /// Copies only explicitly listed support files (native dependencies). User-owned files such
        /// as music-replacer.json are never overwritten by this path.
        /// </summary>
        private int CopySupportFiles(string gameFolderPath, string sourceFolder, string modsFolder)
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
                RecordOwnedFile(gameFolderPath, target);
                copied++;
            }
            return copied;
        }

        public static void RecordInstalledFile(string gameFolderPath, string filePath)
        {
            if (string.IsNullOrWhiteSpace(gameFolderPath) || string.IsNullOrWhiteSpace(filePath))
                return;
            if (!File.Exists(filePath))
                return;
            RecordOwnedFile(gameFolderPath, filePath);
        }

        private static string GetOwnedFilesManifestPath(string gameFolderPath) =>
            Path.Combine(AsherPaths.GetRuntimeFolderPath(gameFolderPath), OwnedFilesManifestName);

        private static void RecordOwnedFile(string gameFolderPath, string filePath)
        {
            try
            {
                var runtimeRoot = Path.GetFullPath(AsherPaths.GetRuntimeFolderPath(gameFolderPath));
                var fullPath = Path.GetFullPath(filePath);
                if (!IsUnderRoot(runtimeRoot, fullPath))
                    return;

                var manifestPath = GetOwnedFilesManifestPath(gameFolderPath);
                var manifest = LoadManifest(manifestPath) ?? new OwnedFilesManifest();
                var relative = Path.GetRelativePath(runtimeRoot, fullPath).Replace('\\', '/');
                manifest.Files[relative] = Sha256File(fullPath);
                SaveManifest(manifestPath, manifest);
            }
            catch
            {
                // Ownership metadata is best-effort; never fail a copy because manifest write failed.
            }
        }

        private static OwnedFilesManifest? LoadManifest(string manifestPath)
        {
            if (!File.Exists(manifestPath))
                return null;
            try
            {
                return JsonSerializer.Deserialize<OwnedFilesManifest>(
                    File.ReadAllText(manifestPath),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch
            {
                return null;
            }
        }

        private static void SaveManifest(string manifestPath, OwnedFilesManifest manifest)
        {
            var directory = Path.GetDirectoryName(manifestPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            var temporaryPath = manifestPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(manifest, ManifestJsonOptions));
                File.Move(temporaryPath, manifestPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        private static bool IsUnderRoot(string root, string path)
        {
            var normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                 + Path.DirectorySeparatorChar;
            return path.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase);
        }

        private static string Sha256File(string path)
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }

        public void CleanRuntimeFiles(string gameFolderPath)
        {
            var asherFolder = AsherPaths.GetRuntimeFolderPath(gameFolderPath);
            if (!Directory.Exists(asherFolder))
                return;

            var runtimeRoot = Path.GetFullPath(asherFolder);
            var manifestPath = GetOwnedFilesManifestPath(gameFolderPath);
            var manifest = LoadManifest(manifestPath);
            var manifestFiles = manifest?.Files ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            foreach (var (relative, expectedHash) in manifestFiles)
            {
                foreach (var fullPath in GetOwnedFileCandidates(runtimeRoot, relative))
                {
                    if (!IsUnderRoot(runtimeRoot, fullPath) || !File.Exists(fullPath))
                        continue;

                    try
                    {
                        if (!string.Equals(Sha256File(fullPath), expectedHash, StringComparison.OrdinalIgnoreCase))
                            continue;
                        File.Delete(fullPath);
                        break;
                    }
                    catch
                    {
                        // Best effort - locked files must not abort uninstall.
                    }
                }
                // Modified user files are intentionally preserved.
            }

            // Legacy installs had no ownership manifest: remove only known Asher files and
            // notice/readme, never arbitrary user mods or unknown files.
            if (manifest == null)
            {
                foreach (var fileName in RequiredRuntimeFiles.Concat(new[] { "LEIA-ME.txt", "install.json" }))
                    DeleteFileBestEffort(Path.Combine(asherFolder, fileName));

                var modsFolder = AsherPaths.GetModsFolderPath(gameFolderPath);
                var disabledFolder = AsherPaths.GetDisabledModsFolderPath(gameFolderPath);
                foreach (var fileName in DefaultModFiles
                             .Concat(DefaultDisabledModFiles)
                             .Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    DeleteFileBestEffort(Path.Combine(modsFolder, fileName));
                    DeleteFileBestEffort(Path.Combine(disabledFolder, fileName));
                }

                foreach (var relative in DefaultModSupportFiles)
                {
                    if (string.IsNullOrWhiteSpace(relative))
                        continue;
                    var normalized = relative.Replace('/', Path.DirectorySeparatorChar)
                        .Replace('\\', Path.DirectorySeparatorChar);
                    DeleteFileBestEffort(Path.Combine(modsFolder, normalized));
                }
            }

            try
            {
                if (File.Exists(manifestPath))
                    File.Delete(manifestPath);
            }
            catch
            {
                // Best effort.
            }

            CleanPatchConfiguration(gameFolderPath);
            RemoveEmptyDirectories(asherFolder);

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
                    // Ignore - may be locked or absent after migration.
                }
            }
        }

        /// <summary>
        /// A default mod toggled through the Patch Manager moves between Mods/ and Mods/disabled/
        /// without rewriting the ownership manifest, so both locations are checked for the hash.
        /// </summary>
        private static IEnumerable<string> GetOwnedFileCandidates(string runtimeRoot, string relative)
        {
            var normalized = relative.Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar);
            yield return Path.GetFullPath(Path.Combine(runtimeRoot, normalized));

            var modsPrefix = AsherPaths.ModsFolderName + Path.DirectorySeparatorChar;
            var disabledPrefix = modsPrefix + AsherPaths.DisabledModsFolderName + Path.DirectorySeparatorChar;
            if (normalized.StartsWith(disabledPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var moved = Path.Combine(
                    AsherPaths.ModsFolderName,
                    normalized.Substring(disabledPrefix.Length));
                yield return Path.GetFullPath(Path.Combine(runtimeRoot, moved));
            }
            else if (normalized.StartsWith(modsPrefix, StringComparison.OrdinalIgnoreCase))
            {
                var moved = Path.Combine(
                    AsherPaths.ModsFolderName,
                    AsherPaths.DisabledModsFolderName,
                    normalized.Substring(modsPrefix.Length));
                yield return Path.GetFullPath(Path.Combine(runtimeRoot, moved));
            }
        }

        /// <summary>
        /// Removes per-installation patch configuration owned by Asher modules: Content Patcher
        /// manifests/assets and Music Replacer configs/assets. Custom mods, saves, backups and logs
        /// remain untouched.
        /// </summary>
        private static void CleanPatchConfiguration(string gameFolderPath)
        {
            var patchesFolder = AsherPaths.GetPatchesFolderPath(gameFolderPath);
            DeleteFileBestEffort(Path.Combine(patchesFolder, ContentPatchStore.ConfigFileName));
            DeleteFileBestEffort(Path.Combine(patchesFolder, ContentPatchStore.V2ConfigFileName));
            DeleteDirectoryBestEffort(Path.Combine(patchesFolder, ContentPatchStore.AssetsFolderName));

            var modsFolder = AsherPaths.GetModsFolderPath(gameFolderPath);
            foreach (var folderName in new[]
                     {
                         MusicReplacerLegacyMigration.NewFolderName,
                         MusicReplacerLegacyMigration.LegacyFolderName
                     })
            {
                var moduleFolder = Path.Combine(modsFolder, folderName);
                DeleteFileBestEffort(Path.Combine(moduleFolder, MusicReplacerLegacyMigration.NewConfigName));
                DeleteFileBestEffort(Path.Combine(moduleFolder, MusicReplacerLegacyMigration.LegacyConfigName));
                DeleteDirectoryBestEffort(Path.Combine(moduleFolder, "Assets"));
            }
        }

        private static void DeleteFileBestEffort(string path)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch
            {
                // Best effort.
            }
        }

        private static void DeleteDirectoryBestEffort(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
            }
            catch
            {
                // Best effort.
            }
        }

        private static void RemoveEmptyDirectories(string root)
        {
            if (!Directory.Exists(root))
                return;
            foreach (var directory in Directory.GetDirectories(root))
            {
                var directoryName = Path.GetFileName(directory);
                if (ShouldPreserveAsherSubfolder(directoryName))
                    continue;
                RemoveEmptyDirectories(directory);
                try
                {
                    if (!Directory.EnumerateFileSystemEntries(directory).Any())
                        Directory.Delete(directory);
                }
                catch
                {
                    // Best effort.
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
                        throw new InvalidOperationException(
                            "0Harmony.dll incompatível: foi copiada de um target .NET moderno (net8/net10). " +
                            "Use a versão net472 de packages\\Lib.Harmony.2.4.2\\lib\\net472.");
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
