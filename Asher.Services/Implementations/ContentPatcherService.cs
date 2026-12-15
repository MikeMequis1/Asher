using Asher.Services.Application.Contracts;
using Asher.Services.ContentPatcher;
using Asher.Services.Interfaces;
using System.Runtime.InteropServices;

namespace Asher.Services.Implementations
{
    /// <summary>
    /// Manages content replacements by copying source assets into
    /// <c>&lt;game&gt;/Asher/patches/assets</c> and updating <c>content.json</c>.
    /// The runtime ContentPatcher mod applies them at game start.
    /// </summary>
    public sealed class ContentPatcherService : IContentPatcherService
    {
        private const string LoadAction = "Load";
        private const string V2ManifestFileName = "content-v2.json";

        private static readonly StringComparison PathComparison =
            RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? StringComparison.OrdinalIgnoreCase
                : StringComparison.Ordinal;

        private readonly IGameLaunchService _gameLaunchService;

        public ContentPatcherService(IGameLaunchService gameLaunchService)
        {
            _gameLaunchService = gameLaunchService;
        }

        public ContentPatcherStateDto GetState()
        {
            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder))
                return new ContentPatcherStateDto { Message = "No active Dust installation is available." };

            var patchesFolder = ContentPatchStore.GetPatchesFolder(gameFolder);
            var v1 = File.Exists(ContentPatchStore.GetConfigPath(gameFolder));
            var v2 = File.Exists(Path.Combine(patchesFolder, V2ManifestFileName));
            return new ContentPatcherStateDto
            {
                V1ManifestPresent = v1,
                V2ManifestPresent = v2,
                V2Active = v2,
                Message = v2
                    ? "content-v2.json is active. The manager v1 editor cannot safely edit v2 manifests and has been disabled to preserve the file."
                    : v1
                        ? "content.json is active."
                        : "No Content Patcher manifest is configured."
            };
        }

        private static bool HasV2Manifest(string gameFolder) =>
            File.Exists(Path.Combine(ContentPatchStore.GetPatchesFolder(gameFolder), V2ManifestFileName));

        public Task<IReadOnlyList<ContentReplacement>> GetReplacementsAsync()
        {
            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder))
                return Task.FromResult<IReadOnlyList<ContentReplacement>>(Array.Empty<ContentReplacement>());
            if (HasV2Manifest(gameFolder))
                return Task.FromResult<IReadOnlyList<ContentReplacement>>(Array.Empty<ContentReplacement>());

            var config = ContentPatchStore.Load(gameFolder);
            var replacements = config.Changes
                .Select(entry => new ContentReplacement
                {
                    Target = ContentPatchStore.NormalizeTarget(entry.Target),
                    FromFile = entry.FromFile,
                    IsEnabled = entry.Enabled
                })
                .OrderBy(r => r.Target, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Task.FromResult<IReadOnlyList<ContentReplacement>>(replacements);
        }

        public Task<bool> AddReplacementAsync(string target, string sourceFilePath)
        {
            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder) || HasV2Manifest(gameFolder))
                return Task.FromResult(false);

            var normalizedTarget = ContentPatchStore.NormalizeTarget(target);
            if (string.IsNullOrWhiteSpace(normalizedTarget))
                return Task.FromResult(false);

            if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
                return Task.FromResult(false);

            try
            {
                var config = ContentPatchStore.Load(gameFolder);
                var existing = FindEntry(config, normalizedTarget);
                var relativeFromFile = ImportAsset(
                    gameFolder,
                    config,
                    existing,
                    normalizedTarget,
                    sourceFilePath);
                var previousFromFile = existing?.FromFile;

                if (existing != null)
                {
                    existing.Target = normalizedTarget;
                    existing.FromFile = relativeFromFile;
                    existing.Enabled = true;
                    existing.Action = LoadAction;
                }
                else
                {
                    config.Changes.Add(new ContentPatchEntry
                    {
                        Action = LoadAction,
                        Target = normalizedTarget,
                        FromFile = relativeFromFile,
                        Enabled = true
                    });
                }

                ContentPatchStore.Save(gameFolder, config);

                if (existing != null && previousFromFile != null)
                    RemoveAssetIfUnreferenced(gameFolder, config, previousFromFile);

                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        /// <summary>
        /// Updates one existing entry in place. A null/empty source keeps the current asset;
        /// a source inside assets/ is referenced directly and never copied over itself.
        /// </summary>
        public Task<bool> UpdateReplacementAsync(
            string originalTarget,
            string target,
            string? sourceFilePath,
            bool enabled)
        {
            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder) || HasV2Manifest(gameFolder))
                return Task.FromResult(false);

            var normalizedOriginal = ContentPatchStore.NormalizeTarget(originalTarget);
            var normalizedTarget = ContentPatchStore.NormalizeTarget(target);
            if (string.IsNullOrWhiteSpace(normalizedOriginal) || string.IsNullOrWhiteSpace(normalizedTarget))
                return Task.FromResult(false);

            if (!string.IsNullOrWhiteSpace(sourceFilePath) && !File.Exists(sourceFilePath))
                return Task.FromResult(false);

            var config = ContentPatchStore.Load(gameFolder);
            var entry = FindEntry(config, normalizedOriginal);
            if (entry == null)
                return Task.FromResult(false);

            var conflict = config.Changes.FirstOrDefault(change =>
                !ReferenceEquals(change, entry)
                && string.Equals(
                    ContentPatchStore.NormalizeTarget(change.Target),
                    normalizedTarget,
                    StringComparison.OrdinalIgnoreCase));
            if (conflict != null)
                return Task.FromResult(false);

            try
            {
                var previousFromFile = entry.FromFile;
                var nextFromFile = previousFromFile;

                if (!string.IsNullOrWhiteSpace(sourceFilePath))
                {
                    nextFromFile = ImportAsset(
                        gameFolder,
                        config,
                        entry,
                        normalizedTarget,
                        sourceFilePath);
                }

                entry.Target = normalizedTarget;
                entry.FromFile = nextFromFile;
                entry.Enabled = enabled;
                entry.Action = LoadAction;

                ContentPatchStore.Save(gameFolder, config);

                if (!string.IsNullOrWhiteSpace(previousFromFile)
                    && !SameFromFile(previousFromFile, nextFromFile))
                {
                    RemoveAssetIfUnreferenced(gameFolder, config, previousFromFile);
                }

                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        public Task<bool> RemoveReplacementAsync(string target)
        {
            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder) || HasV2Manifest(gameFolder))
                return Task.FromResult(false);

            var normalizedTarget = ContentPatchStore.NormalizeTarget(target);
            var config = ContentPatchStore.Load(gameFolder);
            var entry = FindEntry(config, normalizedTarget);

            if (entry == null)
                return Task.FromResult(false);

            try
            {
                config.Changes.Remove(entry);
                ContentPatchStore.Save(gameFolder, config);
                RemoveAssetIfUnreferenced(gameFolder, config, entry.FromFile);
                return Task.FromResult(true);
            }
            catch
            {
                return Task.FromResult(false);
            }
        }

        public Task<bool> SetReplacementEnabledAsync(string target, bool enabled)
        {
            var gameFolder = _gameLaunchService.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder) || HasV2Manifest(gameFolder))
                return Task.FromResult(false);

            var config = ContentPatchStore.Load(gameFolder);
            var entry = FindEntry(config, ContentPatchStore.NormalizeTarget(target));
            if (entry == null)
                return Task.FromResult(false);

            entry.Enabled = enabled;
            ContentPatchStore.Save(gameFolder, config);
            return Task.FromResult(true);
        }

        private static ContentPatchEntry? FindEntry(ContentPatchConfig config, string normalizedTarget) =>
            config.Changes.FirstOrDefault(change =>
                string.Equals(
                    ContentPatchStore.NormalizeTarget(change.Target),
                    normalizedTarget,
                    StringComparison.OrdinalIgnoreCase));

        /// <summary>
        /// Returns the manifest FromFile for the source. Files already under assets/ are
        /// referenced as-is (never copied onto themselves); external files are copied to a
        /// target-based name that no other entry is using.
        /// </summary>
        private static string ImportAsset(
            string gameFolder,
            ContentPatchConfig config,
            ContentPatchEntry? current,
            string target,
            string sourceFilePath)
        {
            var patchesFolder = Path.GetFullPath(ContentPatchStore.GetPatchesFolder(gameFolder));
            var assetsFolder = Path.GetFullPath(ContentPatchStore.GetAssetsFolder(gameFolder));
            var fullSource = Path.GetFullPath(sourceFilePath);

            if (IsInside(assetsFolder, fullSource))
                return ToFromFile(patchesFolder, fullSource);

            Directory.CreateDirectory(assetsFolder);

            var fileName = BuildAvailableFileName(config, current, target, Path.GetExtension(fullSource));
            var destinationPath = Path.Combine(assetsFolder, fileName);

            if (!PathsEqual(destinationPath, fullSource))
                File.Copy(fullSource, destinationPath, overwrite: true);

            return $"{ContentPatchStore.AssetsFolderName}/{fileName}".Replace('\\', '/');
        }

        private static string BuildAvailableFileName(
            ContentPatchConfig config,
            ContentPatchEntry? current,
            string target,
            string extension)
        {
            var baseName = ContentPatchStore.BuildAssetFileName(target, extension);
            var candidate = baseName;
            var counter = 1;

            while (IsReferencedByAnotherEntry(config, current, $"assets/{candidate}"))
            {
                candidate = $"{Path.GetFileNameWithoutExtension(baseName)}-{counter}{Path.GetExtension(baseName)}";
                counter++;
            }

            return candidate;
        }

        private static bool IsReferencedByAnotherEntry(
            ContentPatchConfig config,
            ContentPatchEntry? current,
            string relativeFromFile) =>
            config.Changes.Any(change =>
                !ReferenceEquals(change, current)
                && SameFromFile(change.FromFile, relativeFromFile));

        private static void RemoveAssetIfUnreferenced(
            string gameFolder,
            ContentPatchConfig config,
            string? fromFile)
        {
            if (string.IsNullOrWhiteSpace(fromFile))
                return;

            if (config.Changes.Any(change => SameFromFile(change.FromFile, fromFile)))
                return;

            ContentPatchStore.RemoveOrphanedAsset(gameFolder, fromFile);
        }

        private static bool IsInside(string root, string path)
        {
            var normalizedRoot = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                 + Path.DirectorySeparatorChar;
            return path.StartsWith(normalizedRoot, PathComparison);
        }

        private static string ToFromFile(string patchesFolder, string fullPath)
        {
            var relative = Path.GetRelativePath(patchesFolder, fullPath);
            return relative.Replace('\\', '/');
        }

        private static bool PathsEqual(string left, string right) =>
            string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), PathComparison);

        private static bool SameFromFile(string? left, string? right)
        {
            if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
                return false;

            return string.Equals(
                NormalizeFromFile(left),
                NormalizeFromFile(right),
                PathComparison);
        }

        private static string NormalizeFromFile(string fromFile) =>
            fromFile.Trim()
                .Replace('\\', '/')
                .TrimStart('/')
                .TrimStart('.')
                .TrimStart('/');
    }
}
