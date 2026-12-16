using System.Text.Json;
using Asher.Core;

namespace Asher.Services.ContentPatcher
{
    /// <summary>
    /// Reads/writes the content.json manifest and its assets/ folder under
    /// <c>&lt;game&gt;/Asher/patches</c>. The runtime patch consumes the same layout.
    /// </summary>
    public static class ContentPatchStore
    {
        public const string ConfigFileName = "content.json";
        public const string V2ConfigFileName = "content-v2.json";
        public const string AssetsFolderName = "assets";
        public const string CurrentFormat = "1.0.0";

        private static readonly JsonSerializerOptions SerializerOptions = new()
        {
            WriteIndented = true
        };

        public static string GetPatchesFolder(string gameFolder) =>
            AsherPaths.GetPatchesFolderPath(gameFolder);

        public static string GetConfigPath(string gameFolder) =>
            Path.Combine(GetPatchesFolder(gameFolder), ConfigFileName);

        public static string GetAssetsFolder(string gameFolder) =>
            Path.Combine(GetPatchesFolder(gameFolder), AssetsFolderName);

        public static ContentPatchConfig Load(string gameFolder)
        {
            var configPath = GetConfigPath(gameFolder);
            if (!File.Exists(configPath))
                return new ContentPatchConfig();

            var json = File.ReadAllText(configPath);
            return JsonSerializer.Deserialize<ContentPatchConfig>(json) ?? new ContentPatchConfig();
        }

        public static void Save(string gameFolder, ContentPatchConfig config)
        {
            var patchesFolder = GetPatchesFolder(gameFolder);
            Directory.CreateDirectory(patchesFolder);
            Directory.CreateDirectory(GetAssetsFolder(gameFolder));

            config.Format = CurrentFormat;
            var json = JsonSerializer.Serialize(config, SerializerOptions);
            var configPath = GetConfigPath(gameFolder);
            var temporaryPath = configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporaryPath, json);
                File.Move(temporaryPath, configPath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temporaryPath))
                    File.Delete(temporaryPath);
            }
        }

        public static string ResolveAssetPath(string gameFolder, string fromFile)
        {
            var patchesFolder = Path.GetFullPath(GetPatchesFolder(gameFolder));
            var relative = fromFile.Replace('/', Path.DirectorySeparatorChar)
                .Replace('\\', Path.DirectorySeparatorChar)
                .TrimStart(Path.DirectorySeparatorChar);

            var resolved = Path.GetFullPath(Path.Combine(patchesFolder, relative));
            var root = patchesFolder.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            // Reject paths that escape the patches folder.
            if (!resolved.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Asset path escapes the patches folder: {fromFile}");

            return resolved;
        }

        public static string NormalizeTarget(string target)
        {
            if (string.IsNullOrWhiteSpace(target))
                return string.Empty;

            var normalized = target.Trim()
                .Replace('\\', '/')
                .TrimStart('/');

            if (normalized.StartsWith("Content/", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring("Content/".Length);

            if (normalized.EndsWith(".xnb", StringComparison.OrdinalIgnoreCase))
                normalized = normalized.Substring(0, normalized.Length - 4);

            return normalized;
        }

        public static string BuildAssetFileName(string target, string sourceExtension)
        {
            var safeTarget = NormalizeTarget(target)
                .Replace('/', '_')
                .Replace('\\', '_');

            var extension = string.IsNullOrWhiteSpace(sourceExtension)
                ? ".png"
                : sourceExtension;

            if (!extension.StartsWith("."))
                extension = "." + extension;

            return safeTarget + extension;
        }

        public static void RemoveOrphanedAsset(string gameFolder, string fromFile)
        {
            if (string.IsNullOrWhiteSpace(fromFile))
                return;

            try
            {
                var assetPath = ResolveAssetPath(gameFolder, fromFile);
                if (File.Exists(assetPath))
                    File.Delete(assetPath);
            }
            catch
            {
                // Best-effort cleanup.
            }
        }
    }
}
