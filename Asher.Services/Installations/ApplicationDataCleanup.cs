using Asher.Core;
using Asher.Core.Models;

namespace Asher.Services.Installations
{
    /// <summary>What a complete cleanup removed and what it could not remove.</summary>
    public sealed class ApplicationDataCleanupReport
    {
        public List<string> RemovedPaths { get; } = new();
        public List<string> FailedPaths { get; } = new();
        public bool Success => FailedPaths.Count == 0;

        public string DescribeRemoved() =>
            RemovedPaths.Count == 0
                ? "No application data files were present."
                : "Removed: " + string.Join("; ", RemovedPaths);

        public string DescribeFailures() =>
            FailedPaths.Count == 0
                ? string.Empty
                : "Could not remove: " + string.Join("; ", FailedPaths);

        public string Describe()
        {
            var failures = DescribeFailures();
            return string.IsNullOrEmpty(failures)
                ? DescribeRemoved()
                : DescribeRemoved() + Environment.NewLine + failures;
        }
    }

    /// <summary>
    /// Removes Asher-owned persistent application data. Only known Asher paths and staging profile
    /// directories are touched; unrelated files in shared directories are preserved.
    /// </summary>
    public static class ApplicationDataCleanup
    {
        private const int DeleteAttempts = 6;
        private const int DeleteRetryDelayMs = 150;

        public static ApplicationDataCleanupReport CleanAll(
            IEnumerable<StagingProfile>? stagingProfiles = null,
            string? configDirectory = null,
            string? localDataDirectory = null,
            string? localSettingsPath = null)
        {
            var report = new ApplicationDataCleanupReport();
            var configDir = Path.GetFullPath(configDirectory ?? AsherPaths.GetConfigDirectory());
            var localDataDir = Path.GetFullPath(localDataDirectory ?? AsherPaths.GetLocalDataDirectory());
            var localSettings = Path.GetFullPath(localSettingsPath ?? AsherPaths.GetLocalSettingsPath());
            // An explicit --data-dir is an isolated root supplied by tooling; remove its Asher
            // contents but keep the directory itself usable for the next request/restart.
            var preserveRoots = configDirectory == null
                                && localDataDirectory == null
                                && localSettingsPath == null
                                && AsherPaths.ConfigDirectoryOverride != null;

            // Shared catalog/settings are removed last and only after every mandatory cleanup
            // step succeeded, so a failed profile removal keeps the references needed for retry.
            RemoveStagingProfiles(stagingProfiles, report);
            if (!report.Success)
                return report;

            var sameRoot = string.Equals(configDir, localDataDir, StringComparison.OrdinalIgnoreCase);
            if (sameRoot)
            {
                if (preserveRoots)
                {
                    DeleteDirectory(Path.Combine(localDataDir, "Staging"), report);
                    if (!report.Success)
                        return report;
                    DeleteSettingsFiles(configDir, report);
                    return report;
                }

                DeleteNonSettingsEntries(configDir, report);
                if (!report.Success)
                    return report;
                DeleteSettingsFiles(configDir, report);
                if (!report.Success)
                    return report;
                PruneEmptyDirectory(configDir, report);
                return report;
            }

            if (preserveRoots)
            {
                DeleteDirectory(Path.Combine(localDataDir, "Staging"), report);
            }
            else
            {
                DeleteDirectory(localDataDir, report);
            }
            if (!report.Success)
                return report;

            DeleteNonSettingsEntries(configDir, report);
            if (!report.Success)
                return report;

            var localSettingsDir = Path.GetDirectoryName(localSettings);
            if (!string.IsNullOrWhiteSpace(localSettingsDir)
                && !string.Equals(localSettingsDir, configDir, StringComparison.OrdinalIgnoreCase))
            {
                DeleteSettingsFiles(localSettingsDir, report);
                if (!report.Success)
                    return report;
            }

            DeleteSettingsFiles(configDir, report);
            if (!report.Success)
                return report;
            if (!preserveRoots)
                PruneEmptyDirectory(configDir, report);

            return report;
        }

        private static void DeleteNonSettingsEntries(string directory, ApplicationDataCleanupReport report)
        {
            if (!Directory.Exists(directory))
                return;

            try
            {
                foreach (var child in Directory.EnumerateDirectories(directory).ToList())
                    DeleteDirectory(child, report);

                foreach (var file in Directory.EnumerateFiles(directory).ToList())
                {
                    if (Path.GetFileName(file).StartsWith(AsherPaths.SettingsFileName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    DeleteFile(file, report);
                }
            }
            catch (Exception ex)
            {
                report.FailedPaths.Add($"{directory}: {ex.Message}");
            }
        }

        /// <summary>Removes only the working-copy directories of the given staging profiles.</summary>
        public static ApplicationDataCleanupReport CleanStagingProfiles(
            IEnumerable<StagingProfile>? stagingProfiles)
        {
            var report = new ApplicationDataCleanupReport();
            RemoveStagingProfiles(stagingProfiles, report);
            return report;
        }

        internal static bool DeleteDirectoryForCleanup(string path, ApplicationDataCleanupReport report) =>
            DeleteDirectory(path, report);

        internal static bool DeleteFileForCleanup(string path, ApplicationDataCleanupReport report)
        {
            if (!File.Exists(path))
                return true;
            DeleteFile(path, report);
            return !File.Exists(path);
        }

        private static void RemoveStagingProfiles(
            IEnumerable<StagingProfile>? stagingProfiles,
            ApplicationDataCleanupReport report)
        {
            if (stagingProfiles == null)
                return;

            foreach (var profile in stagingProfiles)
            {
                if (string.IsNullOrWhiteSpace(profile?.RootPath))
                    continue;

                string root;
                try
                {
                    root = Path.GetFullPath(profile.RootPath);
                }
                catch
                {
                    report.FailedPaths.Add(profile.RootPath);
                    continue;
                }

                if (IsSharedDataRoot(root))
                {
                    report.FailedPaths.Add($"{profile.RootPath} (refused shared Asher data root)");
                    continue;
                }

                if (!DeleteDirectory(root, report))
                    continue;

                var installationDir = Path.GetDirectoryName(root);
                if (!string.IsNullOrWhiteSpace(installationDir) && IsAsherStagingParent(installationDir))
                {
                    PruneEmptyDirectory(installationDir, report);
                    var stagingRoot = Path.GetDirectoryName(installationDir);
                    if (!string.IsNullOrWhiteSpace(stagingRoot)
                        && Directory.Exists(stagingRoot)
                        && !Directory.EnumerateFileSystemEntries(stagingRoot).Any())
                    {
                        PruneEmptyDirectory(stagingRoot, report);
                    }
                }
            }
        }

        private static bool IsSharedDataRoot(string fullPath)
        {
            try
            {
                var normalized = Path.GetFullPath(fullPath)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                foreach (var shared in new[]
                         {
                             AsherPaths.GetConfigDirectory(),
                             AsherPaths.GetLocalDataDirectory()
                         })
                {
                    if (string.IsNullOrWhiteSpace(shared))
                        continue;
                    var candidate = Path.GetFullPath(shared)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(normalized, candidate, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static bool IsAsherStagingParent(string path)
        {
            // Staging layout is <staging-root>/<installation-id>/<session-id>. Only prune that
            // installation-id directory; never remove the user-selected staging root itself.
            if (!Directory.Exists(path))
                return false;
            return string.IsNullOrEmpty(Directory.EnumerateFileSystemEntries(path).FirstOrDefault());
        }

        private static void PruneEmptyDirectory(string path, ApplicationDataCleanupReport report)
        {
            try
            {
                if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
                {
                    Directory.Delete(path);
                    report.RemovedPaths.Add(path);
                }
            }
            catch (Exception ex)
            {
                report.FailedPaths.Add($"{path}: {ex.Message}");
            }
        }

        private static void DeleteSettingsFiles(string directory, ApplicationDataCleanupReport report)
        {
            if (!Directory.Exists(directory))
                return;

            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(
                    directory,
                    AsherPaths.SettingsFileName + "*",
                    SearchOption.TopDirectoryOnly).ToList();
            }
            catch (Exception ex)
            {
                report.FailedPaths.Add($"{directory}: {ex.Message}");
                return;
            }

            foreach (var file in files)
                DeleteFile(file, report);
        }

        private static bool DeleteDirectory(string path, ApplicationDataCleanupReport report)
        {
            if (!Directory.Exists(path))
                return true;

            if (!IsSafeOwnedPath(path))
            {
                report.FailedPaths.Add($"{path} (refused unsafe directory path)");
                return false;
            }

            Exception? lastError = null;
            for (var attempt = 0; attempt < DeleteAttempts; attempt++)
            {
                try
                {
                    ClearReadOnlyAttributes(path);
                    Directory.Delete(path, recursive: true);
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }

                if (!Directory.Exists(path))
                {
                    report.RemovedPaths.Add(path);
                    return true;
                }

                if (attempt + 1 < DeleteAttempts)
                    Thread.Sleep(DeleteRetryDelayMs);
            }

            report.FailedPaths.Add($"{path}: {lastError?.Message ?? "directory still exists"}");
            return false;
        }

        private static void DeleteFile(string path, ApplicationDataCleanupReport report)
        {
            if (!File.Exists(path))
                return;

            Exception? lastError = null;
            for (var attempt = 0; attempt < DeleteAttempts; attempt++)
            {
                try
                {
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                    File.Delete(path);
                }
                catch (Exception ex)
                {
                    lastError = ex;
                }

                if (!File.Exists(path))
                {
                    report.RemovedPaths.Add(path);
                    return;
                }

                if (attempt + 1 < DeleteAttempts)
                    Thread.Sleep(DeleteRetryDelayMs);
            }

            report.FailedPaths.Add($"{path}: {lastError?.Message ?? "file still exists"}");
        }

        private static void ClearReadOnlyAttributes(string root)
        {
            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var attributes = File.GetAttributes(file);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                        File.SetAttributes(file, attributes & ~FileAttributes.ReadOnly);
                }
                catch
                {
                    // The delete attempt below reports any real failure.
                }
            }
        }

        private static bool IsSafeOwnedPath(string path)
        {
            try
            {
                var full = Path.GetFullPath(path)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var root = Path.GetPathRoot(full)?
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.IsNullOrWhiteSpace(full)
                    || string.Equals(full, root, StringComparison.OrdinalIgnoreCase)
                    || !Path.IsPathRooted(full))
                    return false;

                foreach (var protectedPath in new[]
                         {
                             Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                             Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                             Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                             Path.GetTempPath()
                         })
                {
                    if (string.IsNullOrWhiteSpace(protectedPath))
                        continue;
                    var normalizedProtected = Path.GetFullPath(protectedPath)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    if (string.Equals(full, normalizedProtected, StringComparison.OrdinalIgnoreCase))
                        return false;
                }

                return true;
            }
            catch
            {
                return false;
            }
        }
    }
}
