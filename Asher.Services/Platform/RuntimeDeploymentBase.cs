using Asher.Core;
using Asher.Services.Interfaces;
using System.Reflection;
using System.Reflection.Metadata;
using System.Security.Cryptography;
using System.Text.Json;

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
            var modsFolder = AsherPaths.GetModsFolderPath(gameFolderPath);
            Directory.CreateDirectory(modsFolder);

            var disabledModsFolder = AsherPaths.GetDisabledModsFolderPath(gameFolderPath);

            var copied = 0;
            foreach (var sourceFolder in defaultModsSourceCandidates)
            {
                if (!Directory.Exists(sourceFolder))
                    continue;

                copied += CopyMods(gameFolderPath, sourceFolder, modsFolder, DefaultModFiles);
                copied += CopyDisabledMods(gameFolderPath, sourceFolder, modsFolder, disabledModsFolder);
                copied += CopySupportFiles(gameFolderPath, sourceFolder, modsFolder);

                if (copied > 0)
                    return copied;
            }

            return copied;
        }

        private static int CopyMods(
            string gameFolderPath,
            string sourceFolder,
            string destinationFolder,
            IReadOnlyList<string> fileNames)
        {
            var copied = 0;
            foreach (var fileName in fileNames)
            {
                var sourcePath = Path.Combine(sourceFolder, fileName);
                if (!File.Exists(sourcePath))
                    continue;

                Directory.CreateDirectory(destinationFolder);
                var destinationPath = Path.Combine(destinationFolder, fileName);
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
            string disabledModsFolder)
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
                var destinationPath = Path.Combine(disabledModsFolder, fileName);
                File.Copy(sourcePath, destinationPath, overwrite: true);
                RecordOwnedFile(gameFolderPath, destinationPath);
                copied++;
            }

            return copied;
        }

        /// <summary>
        /// Copies only explicitly listed support files (native dependencies). User-owned files such
        /// as audio.json are never overwritten by this path.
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
                var normalizedRelative = relative.Replace('/', Path.DirectorySeparatorChar)
                    .Replace('\\', Path.DirectorySeparatorChar);
                var fullPath = Path.GetFullPath(Path.Combine(runtimeRoot, normalizedRelative));
                if (!IsUnderRoot(runtimeRoot, fullPath) || !File.Exists(fullPath))
                    continue;

                try
                {
                    if (string.Equals(Sha256File(fullPath), expectedHash, StringComparison.OrdinalIgnoreCase))
                        File.Delete(fullPath);
                    // Modified user files are intentionally preserved.
                }
                catch
                {
                    // Best effort - locked files must not abort uninstall.
                }
            }

            // Legacy installs had no ownership manifest: remove only the known core runtime files and
            // notice/readme, never Mods, patches, configs, assets or unknown user files.
            if (manifest == null)
            {
                foreach (var fileName in RequiredRuntimeFiles.Concat(new[] { "LEIA-ME.txt", "install.json" }))
                {
                    var fullPath = Path.Combine(asherFolder, fileName);
                    try
                    {
                        if (File.Exists(fullPath))
                            File.Delete(fullPath);
                    }
                    catch
                    {
                        // Best effort.
                    }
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
