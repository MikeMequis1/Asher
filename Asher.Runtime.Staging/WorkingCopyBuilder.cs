using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Builds a physically independent working copy of the game inside the staging session.
    /// Hardlinks, junctions and symlinks are deliberately not used: sharing storage would let a
    /// write in the copy reach the original installation.
    /// </summary>
    public sealed class WorkingCopyBuilder : IWorkingCopyBuilder
    {
        private const string ResultComplete = "complete";
        private const string ResultAlreadyComplete = "already-complete";
        private const string ResultFailed = "failed";

        private static readonly string[] CriticalRelativePaths =
        {
            "Asher/Asher.Runtime.dll",
            "Asher/Asher.SDK.dll",
            "Asher/0Harmony.dll"
        };

        private static readonly string[] FreshInstallExclusions =
        {
            "Asher",
            "Asher.Backup",
            "Asher.App",
            "Uninstall-Asher.cmd",
            "Uninstall-Asher.ps1"
        };

        private readonly IPathInspector _inspector;
        private readonly IStagingLog _log;
        private readonly Func<string, bool> _isReparse;
        private readonly Action<string, string> _copyFile;

        public WorkingCopyBuilder(
            IPathInspector inspector,
            IStagingLog log,
            Func<string, bool> reparseCheck = null,
            Action<string, string> copyFile = null)
        {
            _inspector = inspector ?? new WindowsPathInspector();
            _log = log ?? new NullStagingLog();
            _isReparse = reparseCheck ?? IsReparse;
            _copyFile = copyFile ?? ((source, destination) => File.Copy(source, destination, false));
        }

        public static GameDistribution DetectDistribution(string sourceRoot)
        {
            if (string.IsNullOrWhiteSpace(sourceRoot) || !Directory.Exists(sourceRoot))
                return GameDistribution.Unknown;

            var gog = false;
            var steam = false;
            foreach (var file in Directory.GetFiles(sourceRoot))
            {
                var name = Path.GetFileName(file);
                if (name.StartsWith("goggame-", StringComparison.OrdinalIgnoreCase)
                    && name.EndsWith(".info", StringComparison.OrdinalIgnoreCase))
                {
                    gog = true;
                }
                if (string.Equals(name, "PartsWrapped.dll", StringComparison.OrdinalIgnoreCase))
                    gog = true;
                if (string.Equals(name, "SteamWrapper.dll", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(name, "steam_api.dll", StringComparison.OrdinalIgnoreCase))
                {
                    steam = true;
                }
            }

            if (gog && !steam) return GameDistribution.Gog;
            if (steam && !gog) return GameDistribution.Steam;
            return GameDistribution.Unknown;
        }

        public WorkingCopyResult Build(WorkingCopyRequest request)
        {
            var result = new WorkingCopyResult();
            try
            {
                var source = StagingPaths.RequireAbsolute(request.SourceRoot, "source installation");
                var destination = StagingPaths.RequireAbsolute(request.DestinationRoot, "working copy destination");
                var sessionRoot = StagingPaths.RequireAbsolute(request.SessionRoot, "session root");

                if (!Directory.Exists(source))
                    return Fail(result, "source installation does not exist: " + source);
                if (!StagingPaths.IsUnder(sessionRoot, destination) || string.Equals(sessionRoot, destination, StringComparison.OrdinalIgnoreCase))
                    return Fail(result, "destination is outside the session: " + destination);
                StagingPaths.RequirePathLength(destination, request.MaxPathLength, "working copy root");

                result.Distribution = DetectDistribution(source);
                result.ManifestPath = request.ManifestPath;

                var entrySource = Path.Combine(source, request.EntryExecutableName);
                var realExeSource = Path.Combine(source, request.RealExecutableName);
                var fresh = request.PrepareForFreshInstall;
                var hasRealExe = File.Exists(realExeSource);
                var entrySourcePath = fresh && hasRealExe ? realExeSource : entrySource;
                var entrySourceLabel = fresh && hasRealExe ? request.RealExecutableName : request.EntryExecutableName;
                var backupConfigSource = fresh && hasRealExe
                    ? Path.Combine(source, "Asher", "Asher.Backup", request.EntryExecutableName + ".config")
                    : null;
                if (backupConfigSource != null && !File.Exists(backupConfigSource))
                    backupConfigSource = null;

                if (Directory.Exists(destination) && HasEntries(destination))
                {
                    var previous = SessionManifest.Load(request.ManifestPath);
                    if (previous["result"] == ResultComplete && SameRequest(previous, source, destination))
                    {
                        var check = VerifyCritical(source, destination, request, entrySourcePath, fresh);
                        if (check == null)
                        {
                            result.Success = true;
                            result.Status = ResultAlreadyComplete;
                            result.Message = "working copy already complete";
                            result.EntryHash = SeedService.Hash(Path.Combine(destination, request.EntryExecutableName));
                            result.RealExeHash = fresh
                                ? string.Empty
                                : SeedService.Hash(Path.Combine(destination, request.RealExecutableName));
                            _log.Info("[workingcopy] already complete: " + destination);
                            return result;
                        }

                        return Fail(result, "existing working copy failed verification: " + check);
                    }

                    return Fail(result, "working copy destination is not empty and has no valid manifest: " + destination);
                }

                // Critical files first: abort before copying gigabytes if the installation is wrong.
                var missing = new List<string>();
                RequireFile(entrySourcePath, entrySourceLabel, missing);
                if (!fresh)
                {
                    RequireFile(realExeSource, request.RealExecutableName, missing);
                    foreach (var relative in CriticalRelativePaths)
                        RequireFile(Path.Combine(source, ToSystemPath(relative)), relative, missing);
                }
                RequireDirectory(source, "data", missing);
                RequireDirectory(source, "content", missing);
                if (missing.Count > 0)
                {
                    result.Missing = missing;
                    return Fail(result, "critical files missing: " + string.Join(", ", missing));
                }

                var entrySourceHash = SeedService.Hash(entrySourcePath);
                var sourceHashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                if (fresh)
                {
                    sourceHashes[request.EntryExecutableName] = entrySourceHash;
                }
                else
                {
                    sourceHashes[request.EntryExecutableName] = entrySourceHash;
                    sourceHashes[request.RealExecutableName] = SeedService.Hash(realExeSource);
                    foreach (var relative in CriticalRelativePaths)
                    {
                        var path = Path.Combine(source, ToSystemPath(relative));
                        sourceHashes[relative] = SeedService.Hash(path);
                    }
                }

                Directory.CreateDirectory(destination);
                var copied = 0;
                long bytes = 0;
                var ignored = new List<string>();

                if (fresh)
                {
                    var target = StagingPaths.CombineUnder(destination, ToSystemPath(request.EntryExecutableName));
                    var directory = Path.GetDirectoryName(target);
                    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                    _copyFile(entrySourcePath, target);
                    File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(entrySourcePath));
                    copied++;
                    bytes += new FileInfo(entrySourcePath).Length;

                    if (backupConfigSource != null)
                    {
                        var configTarget = StagingPaths.CombineUnder(
                            destination,
                            ToSystemPath(request.EntryExecutableName + ".config"));
                        _copyFile(backupConfigSource, configTarget);
                        File.SetLastWriteTimeUtc(configTarget, File.GetLastWriteTimeUtc(backupConfigSource));
                        copied++;
                        bytes += new FileInfo(backupConfigSource).Length;
                    }
                }

                var pendingDirectories = new Stack<string>();
                pendingDirectories.Push(source);
                while (pendingDirectories.Count > 0)
                {
                    var currentDirectory = pendingDirectories.Pop();
                    if (!string.Equals(currentDirectory, source, StringComparison.OrdinalIgnoreCase))
                    {
                        var directoryRelative = RelativeOf(source, currentDirectory);
                        if (IsExcluded(directoryRelative, request))
                            continue;
                        if (_isReparse(currentDirectory))
                            return Fail(result, "source contains a reparse point: " + currentDirectory);
                        Directory.CreateDirectory(
                            StagingPaths.CombineUnder(destination, ToSystemPath(directoryRelative)));
                    }

                    foreach (var sourceFile in Directory.GetFiles(currentDirectory))
                    {
                        var relative = RelativeOf(source, sourceFile);
                        if (IsExcluded(relative, request)
                            || (fresh && IsFreshInstallSkippedFile(relative, request, hasRealExe)))
                        {
                            ignored.Add(relative);
                            continue;
                        }
                        if (_isReparse(sourceFile))
                            return Fail(result, "source contains a reparse point: " + sourceFile);

                        var targetRelative = relative.Replace('\\', '/');
                        if (!StagingPaths.IsValidRelativePath(targetRelative))
                            return Fail(result, "source relative path is not portable: " + relative);

                        var target = StagingPaths.CombineUnder(destination, ToSystemPath(targetRelative));
                        if (target.Length > request.MaxPathLength)
                            return Fail(result, "working copy path exceeds the supported length: " + target);

                        var directory = Path.GetDirectoryName(target);
                        if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                        _copyFile(sourceFile, target);
                        File.SetLastWriteTimeUtc(target, File.GetLastWriteTimeUtc(sourceFile));
                        copied++;
                        bytes += new FileInfo(sourceFile).Length;
                    }

                    foreach (var subdirectory in Directory.GetDirectories(currentDirectory))
                        pendingDirectories.Push(subdirectory);
                }

                var verification = VerifyCritical(source, destination, request, entrySourcePath, fresh);
                if (verification != null)
                    return Fail(result, "post-copy integrity check failed: " + verification);

                foreach (var pair in sourceHashes)
                {
                    var sourcePath = fresh
                        ? entrySourcePath
                        : Path.Combine(source, ToSystemPath(pair.Key));
                    if (SeedService.Hash(sourcePath) != pair.Value)
                        return Fail(result, "source changed during copy: " + (fresh ? entrySourceLabel : pair.Key));
                }

                result.Success = true;
                result.Status = ResultComplete;
                result.Message = "working copy complete";
                result.FilesCopied = copied;
                result.BytesCopied = bytes;
                result.Ignored = ignored;
                result.EntryHash = SeedService.Hash(Path.Combine(destination, request.EntryExecutableName));
                result.RealExeHash = fresh
                    ? string.Empty
                    : SeedService.Hash(Path.Combine(destination, request.RealExecutableName));
                WriteManifest(request, result, null);
                _log.Info("[workingcopy] copied " + copied + " files (" + bytes + " bytes) to " + destination);
                return result;
            }
            catch (Exception ex)
            {
                return Fail(result, ex.GetType().Name + ": " + ex.Message);
            }
        }

        private WorkingCopyResult Fail(WorkingCopyResult result, string message)
        {
            result.Success = false;
            result.Status = ResultFailed;
            result.Message = message;
            _log.Error("[workingcopy] " + message);
            return result;
        }

        private static bool SameRequest(SessionManifest manifest, string source, string destination)
        {
            return string.Equals(manifest["source"], source, StringComparison.OrdinalIgnoreCase)
                   && string.Equals(manifest["destination"], destination, StringComparison.OrdinalIgnoreCase);
        }

        private static bool HasEntries(string directory)
        {
            return Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Length > 0
                   || Directory.GetDirectories(directory, "*", SearchOption.AllDirectories).Length > 0;
        }

        private static void RequireFile(string path, string label, List<string> missing)
        {
            if (!File.Exists(path)) missing.Add(label);
        }

        private static void RequireDirectory(string source, string name, List<string> missing)
        {
            foreach (var directory in Directory.GetDirectories(source))
            {
                if (string.Equals(Path.GetFileName(directory), name, StringComparison.OrdinalIgnoreCase)) return;
            }
            missing.Add(name + "/");
        }

        private static string VerifyCritical(
            string source,
            string destination,
            WorkingCopyRequest request,
            string entrySourcePath,
            bool fresh)
        {
            if (fresh)
            {
                var destinationEntry = Path.Combine(destination, request.EntryExecutableName);
                if (!File.Exists(entrySourcePath))
                    return "source file missing: " + Path.GetFileName(entrySourcePath);
                if (!File.Exists(destinationEntry))
                    return "copied file missing: " + request.EntryExecutableName;
                if (!string.Equals(
                        SeedService.Hash(entrySourcePath),
                        SeedService.Hash(destinationEntry),
                        StringComparison.OrdinalIgnoreCase))
                    return "hash mismatch for " + request.EntryExecutableName;
                return null;
            }

            var files = new List<string>
            {
                request.EntryExecutableName,
                request.RealExecutableName
            };
            files.AddRange(CriticalRelativePaths);

            foreach (var relative in files)
            {
                var systemRelative = ToSystemPath(relative);
                var sourcePath = Path.Combine(source, systemRelative);
                var destinationPath = Path.Combine(destination, systemRelative);
                if (!File.Exists(sourcePath)) return "source file missing: " + relative;
                if (!File.Exists(destinationPath)) return "copied file missing: " + relative;
                var sourceHash = SeedService.Hash(sourcePath);
                var destinationHash = SeedService.Hash(destinationPath);
                if (!string.Equals(sourceHash, destinationHash, StringComparison.OrdinalIgnoreCase))
                    return "hash mismatch for " + relative;
            }

            return null;
        }

        private static bool IsFreshInstallSkippedFile(
            string relative,
            WorkingCopyRequest request,
            bool hasRealExe)
        {
            var normalized = relative.Replace('\\', '/');
            if (string.Equals(normalized, request.EntryExecutableName, StringComparison.OrdinalIgnoreCase)
                || string.Equals(normalized, request.RealExecutableName, StringComparison.OrdinalIgnoreCase))
                return true;
            return hasRealExe
                   && string.Equals(normalized, request.EntryExecutableName + ".config", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsExcluded(string relative, WorkingCopyRequest request)
        {
            if (IsExcluded(relative, request.ExcludedRelativePaths)) return true;
            return request.PrepareForFreshInstall && IsExcluded(relative, FreshInstallExclusions);
        }

        private static bool IsExcluded(string relative, IReadOnlyList<string> exclusions)
        {
            var normalized = relative.Replace('\\', '/');
            foreach (var exclusion in exclusions ?? new string[0])
            {
                var candidate = exclusion.Replace('\\', '/').TrimEnd('/');
                if (string.Equals(normalized, candidate, StringComparison.OrdinalIgnoreCase)) return true;
                if (normalized.StartsWith(candidate + "/", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static bool IsReparse(string path)
        {
            try
            {
                return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            }
            catch
            {
                return true;
            }
        }

        private static string RelativeOf(string root, string path)
        {
            var normalizedRoot = StagingPaths.Normalize(root);
            var normalizedPath = StagingPaths.Normalize(path);
            return normalizedPath.Substring(normalizedRoot.Length)
                .TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private static string ToSystemPath(string relative)
        {
            return relative.Replace('/', Path.DirectorySeparatorChar);
        }

        private static void WriteManifest(WorkingCopyRequest request, WorkingCopyResult result, string error)
        {
            try
            {
                var manifest = new SessionManifest();
                manifest.Set("kind", "workingcopy");
                manifest.Set("source", request.SourceRoot);
                manifest.Set("destination", request.DestinationRoot);
                manifest.Set("distribution", result.Distribution.ToString().ToLowerInvariant());
                manifest.Set("entry", request.EntryExecutableName);
                manifest.Set("entry_sha256", result.EntryHash ?? string.Empty);
                manifest.Set("real_exe", request.RealExecutableName);
                manifest.Set("real_exe_sha256", result.RealExeHash ?? string.Empty);
                foreach (var relative in CriticalRelativePaths)
                {
                    var key = "sha256." + relative.Replace('/', '.');
                    try
                    {
                        manifest.Set(key, SeedService.Hash(Path.Combine(request.DestinationRoot, ToSystemPath(relative))));
                    }
                    catch
                    {
                        manifest.Set(key, "<unavailable>");
                    }
                }
                manifest.Set("files", result.FilesCopied.ToString(CultureInfo.InvariantCulture));
                manifest.Set("bytes", result.BytesCopied.ToString(CultureInfo.InvariantCulture));
                manifest.Set("ignored", string.Join(",", result.Ignored ?? new List<string>()));
                manifest.Set("missing", string.Join(",", result.Missing ?? new List<string>()));
                manifest.Set("error", error ?? string.Empty);
                manifest.Set("created_utc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
                manifest.Set("result", result.Status);
                manifest.Save(request.ManifestPath);
            }
            catch
            {
            }
        }
    }
}

