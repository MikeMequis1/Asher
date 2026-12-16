using Asher.Core;

namespace Asher.Services.Platform
{
    /// <summary>
    /// Non-destructive upgrade path from the retired Asher.Patching.Audio layout. Support files are
    /// migrated before deployment so the new payload lands in the migrated folder; the old module
    /// DLL is retired after the new module was deployed successfully.
    /// </summary>
    public static class MusicReplacerLegacyMigration
    {
        public const string LegacyModuleDll = "Asher.Patching.Audio.dll";
        public const string LegacyFolderName = "Asher.Patching.Audio";
        public const string LegacyConfigName = "audio.json";
        public const string NewModuleDll = "Asher.Patching.MusicReplacer.dll";
        public const string NewFolderName = "Asher.Patching.MusicReplacer";
        public const string NewConfigName = "music-replacer.json";

        public static void MigrateSupportFolder(string gameFolderPath)
        {
            if (string.IsNullOrWhiteSpace(gameFolderPath))
                return;
            string mods = AsherPaths.GetModsFolderPath(gameFolderPath);
            string legacyDir = Path.Combine(mods, LegacyFolderName);
            string newDir = Path.Combine(mods, NewFolderName);
            if (!Directory.Exists(legacyDir))
                return;

            try
            {
                if (!Directory.Exists(newDir))
                {
                    Directory.CreateDirectory(mods);
                    Directory.Move(legacyDir, newDir);
                    RenameConfig(newDir);
                    return;
                }

                string legacyConfig = Path.Combine(legacyDir, LegacyConfigName);
                string newConfig = Path.Combine(newDir, NewConfigName);
                if (File.Exists(legacyConfig) && !File.Exists(newConfig))
                {
                    Directory.CreateDirectory(newDir);
                    File.Move(legacyConfig, newConfig);
                }

                string legacyAssets = Path.Combine(legacyDir, "Assets");
                string newAssets = Path.Combine(newDir, "Assets");
                if (Directory.Exists(legacyAssets))
                {
                    foreach (var file in Directory.EnumerateFiles(legacyAssets, "*", SearchOption.AllDirectories))
                    {
                        string relative = Path.GetRelativePath(legacyAssets, file);
                        string target = Path.Combine(newAssets, relative);
                        if (File.Exists(target))
                            continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                        File.Copy(file, target, overwrite: false);
                    }
                }
            }
            catch
            {
                // Best-effort migration: never fail deployment because user files were locked.
            }
        }

        public static void RetireLegacyModule(string gameFolderPath)
        {
            if (string.IsNullOrWhiteSpace(gameFolderPath))
                return;
            string mods = AsherPaths.GetModsFolderPath(gameFolderPath);
            string disabled = AsherPaths.GetDisabledModsFolderPath(gameFolderPath);
            if (!File.Exists(Path.Combine(mods, NewModuleDll)) &&
                !File.Exists(Path.Combine(disabled, NewModuleDll)))
                return;
            TryDelete(Path.Combine(mods, LegacyModuleDll));
            TryDelete(Path.Combine(disabled, LegacyModuleDll));
        }

        private static void RenameConfig(string directory)
        {
            string oldPath = Path.Combine(directory, LegacyConfigName);
            string newPath = Path.Combine(directory, NewConfigName);
            if (File.Exists(oldPath) && !File.Exists(newPath))
                File.Move(oldPath, newPath);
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
    }
}
