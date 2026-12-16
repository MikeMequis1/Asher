using System.Collections.Concurrent;
using Asher.Core;
using Asher.Core.Installations;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Runtime.Staging;
using Asher.Services.Application;
using Asher.Services.Installations;
using Asher.Services.Interfaces;

namespace Asher.Services.Staging
{
    /// <summary>
    /// Lifecycle of persistent staging profiles derived from GOG installations.
    /// The original installation is only ever read. Every path is canonical and boundary-checked.
    /// </summary>
    public interface IStagingService
    {
        IReadOnlyList<StagingProfile> GetProfiles(string? installationId = null);
        StagingEligibility CanCreate(string installationId);
        StagingProfile Create(string installationId, string? stagingRoot = null, string? displayName = null);
        StagingProfile Rebuild(string stagingId);
        StagingValidation Validate(string stagingId, bool full = false);
        StagingValidation Refresh(string stagingId);
        OperationResult Remove(string stagingId, bool confirmed, bool preserveSaves);
        OperationResult ResolveFolder(string stagingId, out string path);
        OperationResult ResolveLaunch(string stagingId, out string workingCopyPath, out string savesPath);
        bool IsSessionActive();
        string DefaultStagingRoot { get; }
    }

    public sealed class StagingService : IStagingService
    {
        public const string StatusCreating = "creating";
        public const string StatusReady = "ready";
        public const string StatusOutdated = "outdated";
        public const string StatusIncomplete = "incomplete";
        public const string StatusCorrupted = "corrupted";
        public const string StatusFailed = "failed";
        public const int CurrentFingerprintVersion = 3;

        private static readonly string[] CriticalRelativePaths =
        {
            "Asher/Asher.Runtime.dll",
            "Asher/Asher.SDK.dll",
            "Asher/0Harmony.dll"
        };

        // Source GOG files that the staging copy is derived from. The old Asher install is not
        // copied into a fresh staging, so it must not affect the source-change fingerprint.
        private static readonly string[] SourceFingerprintExclusions =
        {
            "Asher",
            "Asher.Backup",
            "Asher.App",
            "unins000.dat",
            "unins000.exe",
            "unins000.ini",
            "unins000.msg",
            "Uninstall-Asher.cmd",
            "Uninstall-Asher.ps1"
        };

        // Files generated or changed while the staging copy runs.
        private static readonly string[] WorkingCopyExclusions =
        {
            "Asher/AsherLogs",
            "Asher/Asher.Backup",
            "unins000.dat",
            "unins000.exe",
            "unins000.ini",
            "unins000.msg",
            "Asher/staging.cfg",
            "Asher/Mods/config",
            "Asher/Mods/cache"
        };

        private readonly ISettingsService _settings;
        private readonly IPlatformInfo _platform;
        private readonly IStagingLog _log = new NullLog();
        private readonly IWorkingCopyBuilder? _builder;
        private readonly Func<bool>? _sessionActiveProbe;
        private readonly IGameInstallationService? _installer;
        private readonly OperationGate _gate;

        public StagingService(
            ISettingsService settings,
            IPlatformInfo platform,
            IWorkingCopyBuilder? builder = null,
            Func<bool>? sessionActiveProbe = null,
            IGameInstallationService? installer = null,
            OperationGate? gate = null)
        {
            _settings = settings;
            _platform = platform;
            _builder = builder;
            _sessionActiveProbe = sessionActiveProbe;
            _installer = installer;
            _gate = gate ?? new OperationGate();
        }

        public string DefaultStagingRoot =>
            Path.Combine(AsherPaths.GetLocalDataDirectory(), "Staging");

        public IReadOnlyList<StagingProfile> GetProfiles(string? installationId = null)
        {
            var settings = _settings.Load();
            var profiles = settings.StagingProfiles ?? new List<StagingProfile>();
            return string.IsNullOrWhiteSpace(installationId)
                ? profiles.OrderBy(p => p.CreatedAtUtc).ToList()
                : profiles.Where(p => string.Equals(p.SourceInstallationId, installationId, StringComparison.Ordinal)).ToList();
        }

        public StagingEligibility CanCreate(string installationId)
        {
            var settings = _settings.Load();
            var installation = settings.Installations?.FirstOrDefault(i => i.Id == installationId);
            if (installation == null)
            {
                return new StagingEligibility
                {
                    CanCreate = false,
                    ReasonCode = "not_found",
                    Reason = "Installation not found."
                };
            }

            var availability = InstallationInspector.GetAvailability(installation.Path, _platform);
            if (availability != GameInstallationAvailability.Valid)
            {
                return new StagingEligibility
                {
                    CanCreate = false,
                    ReasonCode = "unavailable",
                    Reason = "The installation folder is not usable."
                };
            }

            var distribution = WorkingCopyBuilder.DetectDistribution(installation.Path);
            if (distribution != GameDistribution.Gog)
            {
                return new StagingEligibility
                {
                    CanCreate = false,
                    ReasonCode = distribution == GameDistribution.Steam ? "steam_unsupported" : "distribution_unknown",
                    Reason = distribution == GameDistribution.Steam
                        ? "Staging is available only for GOG installations in this version."
                        : "The distribution could not be confirmed as GOG."
                };
            }

            return new StagingEligibility { CanCreate = true, ReasonCode = "ok", Reason = "Eligible." };
        }

        public StagingProfile Create(
            string installationId,
            string? stagingRoot = null,
            string? displayName = null)
        {
            if (!_gate.TryEnter())
                return FailedProfile(string.Empty, installationId, string.Empty,
                    "another staging operation is already running");

            try
            {
                return CreateCore(installationId, stagingRoot, displayName);
            }
            finally
            {
                _gate.Exit();
            }
        }

        private StagingProfile CreateCore(
            string installationId,
            string? stagingRoot,
            string? displayName)
        {
            var settings = _settings.Load();
            var installation = settings.Installations?.FirstOrDefault(i => i.Id == installationId);
            if (installation == null)
                return FailedProfile(string.Empty, installationId, string.Empty, "Installation not found.");

            var eligibility = CanCreate(installationId);
            if (!eligibility.CanCreate)
                return FailedProfile(string.Empty, installationId, installation.Path,
                    eligibility.ReasonCode + ": " + eligibility.Reason);

            var root = string.IsNullOrWhiteSpace(stagingRoot)
                ? string.IsNullOrWhiteSpace(settings.StagingRootPath)
                    ? DefaultStagingRoot
                    : settings.StagingRootPath
                : stagingRoot!;
            var name = NormalizeDisplayName(settings, installationId, displayName);
            string sourcePath;
            try
            {
                root = StagingPaths.RequireAbsolute(root, "staging root");
                sourcePath = StagingPaths.RequireAbsolute(installation.Path, "source installation");
            }
            catch (StagingPathException ex)
            {
                return FailedProfile(string.Empty, installationId, installation.Path, ex.Message);
            }

            var stagingId = "stg-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            var createdAt = DateTime.UtcNow;
            StagingLayout layout;
            try
            {
                layout = StagingLayout.Create(root, installation.Id, stagingId, StagingLayout.DefaultMaxPathLength);
                layout.CreateDirectories();
                var errors = layout.Validate(new WindowsPathInspector());
                if (errors.Count > 0)
                {
                    return FailedProfile(stagingId, installationId, sourcePath, string.Join("; ", errors));
                }
            }
            catch (Exception ex)
            {
                return FailedProfile(stagingId, installationId, sourcePath, ex.GetType().Name + ": " + ex.Message);
            }

            var profile = new StagingProfile
            {
                Id = stagingId,
                DisplayName = name,
                SourceInstallationId = installationId,
                SourcePath = sourcePath,
                SourceDistribution = "gog",
                RootPath = layout.Root,
                WorkingCopyPath = layout.GameCopyPath,
                SavesPath = layout.SavesPath,
                Status = StatusCreating,
                CreatedAtUtc = createdAt,
                LastValidatedAtUtc = createdAt,
                ExecutionEnabled = false
            };

            try
            {
                var source = CaptureSource(sourcePath);
                profile.SourceFingerprint = source.Fingerprint;
                profile.FingerprintVersion = CurrentFingerprintVersion;
                profile.SourceFileCount = source.FileCount;
                profile.SourceByteCount = source.ByteCount;

                AddProfile(settings, profile);

                var request = new WorkingCopyRequest(
                    sourcePath,
                    layout.Root,
                    layout.GameCopyPath,
                    layout.WorkingCopyManifestPath,
                    _platform.GameExecutableName,
                    _platform.RealGameExecutableName)
                {
                    PrepareForFreshInstall = true
                };

                var builder = _builder ?? new WorkingCopyBuilder(new WindowsPathInspector(), _log);
                var copy = builder.Build(request);
                if (!copy.Success)
                    return MarkFailed(profile, "working copy failed: " + copy.Message);
                if (copy.Distribution != GameDistribution.Gog)
                    return MarkFailed(profile, "distribution changed during staging creation: " + copy.Distribution);

                var installed = InstallFreshAsher(layout.GameCopyPath);
                if (!installed.Success)
                    return MarkFailed(profile, "fresh install failed: " + installed.ErrorMessage);
                var exeError = VerifyInstalledOriginalExecutable(layout.GameCopyPath, copy.EntryHash);
                if (exeError != null)
                    return MarkFailed(profile, exeError);
                if (SourceChangedSince(sourcePath, profile.SourceFingerprint))
                    return MarkFailed(profile, "source changed during staging creation");

                profile.CriticalHashes = CaptureCriticalHashes(layout.GameCopyPath);

                // Full-hash baseline for non-critical files. The fresh install writes the current
                // build's runtime/mods, so this baseline is the working copy itself, not the old GOG
                // Asher folder.
                var fullCheck = new FullCopyCheck();
                var copyHashes = CaptureWorkingCopyHashes(layout.GameCopyPath, fullCheck);
                profile.FileCount = fullCheck.FilesChecked;
                profile.ByteCount = fullCheck.BytesChecked;
                WriteHashManifest(Path.Combine(layout.Root, "hashes.txt"), copyHashes);
                profile.HashManifestVersion = 1;
                profile.Status = StatusReady;
                profile.LastValidatedAtUtc = DateTime.UtcNow;
                profile.LastError = string.Empty;
                SaveProfile(profile);
                return profile;
            }
            catch (Exception ex)
            {
                return MarkFailed(profile, ex.GetType().Name + ": " + ex.Message);
            }
        }

        public StagingProfile Rebuild(string stagingId)
        {
            if (!_gate.TryEnter())
                return FailedProfile(string.Empty, string.Empty, string.Empty, "another staging operation is already running");

            try
            {
                return RebuildCore(stagingId);
            }
            finally
            {
                _gate.Exit();
            }
        }

        private StagingProfile RebuildCore(string stagingId)
        {
                var settings = _settings.Load();
                var previous = settings.StagingProfiles?.FirstOrDefault(p => string.Equals(p.Id, stagingId, StringComparison.Ordinal));
                if (previous == null)
                    return FailedProfile(string.Empty, string.Empty, string.Empty, "Staging profile not found.");

                if (IsSessionActive())
                    return FailedProfile(string.Empty, previous.SourceInstallationId, previous.SourcePath,
                        "rebuild is blocked while a staging session is active");

                var sourcePath = previous.SourcePath;
                string stagingRoot;
                try
                {
                    var root = StagingPaths.RequireAbsolute(previous.RootPath, "staging root");
                    stagingRoot = Path.GetDirectoryName(Path.GetDirectoryName(root)!)!;
                }
                catch (StagingPathException ex)
                {
                    return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath, ex.Message);
                }

                var stagingIdNew = "stg-" + Guid.NewGuid().ToString("N").Substring(0, 8);
                StagingLayout layout;
                try
                {
                    layout = StagingLayout.Create(
                        stagingRoot,
                        previous.SourceInstallationId,
                        stagingIdNew,
                        StagingLayout.DefaultMaxPathLength);
                    layout.CreateDirectories();
                    var errors = layout.Validate(new WindowsPathInspector());
                    if (errors.Count > 0)
                    {
                        Cleanup(layout.Root);
                        return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath, string.Join("; ", errors));
                    }
                }
                catch (Exception ex)
                {
                    return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath, ex.GetType().Name + ": " + ex.Message);
                }

                var next = new StagingProfile
                {
                    Id = stagingIdNew,
                    DisplayName = previous.DisplayName,
                    SourceInstallationId = previous.SourceInstallationId,
                    SourcePath = sourcePath,
                    SourceDistribution = "gog",
                    RootPath = layout.Root,
                    WorkingCopyPath = layout.GameCopyPath,
                    SavesPath = layout.SavesPath,
                    Status = StatusCreating,
                    CreatedAtUtc = DateTime.UtcNow,
                    LastValidatedAtUtc = DateTime.UtcNow,
                    ExecutionEnabled = false,
                    IsActive = true
                };

                try
                {
                    var source = CaptureSource(sourcePath);
                    next.SourceFingerprint = source.Fingerprint;
                    next.FingerprintVersion = CurrentFingerprintVersion;
                    next.SourceFileCount = source.FileCount;
                    next.SourceByteCount = source.ByteCount;

                    var request = new WorkingCopyRequest(
                        sourcePath,
                        layout.Root,
                        layout.GameCopyPath,
                        layout.WorkingCopyManifestPath,
                        _platform.GameExecutableName,
                        _platform.RealGameExecutableName)
                    {
                        PrepareForFreshInstall = true
                    };
                    var builder = _builder ?? new WorkingCopyBuilder(new WindowsPathInspector(), _log);
                    var copy = builder.Build(request);
                    if (!copy.Success)
                    {
                        Cleanup(layout.Root);
                        return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath,
                            "rebuild copy failed: " + copy.Message);
                    }
                    if (copy.Distribution != GameDistribution.Gog)
                    {
                        Cleanup(layout.Root);
                        return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath,
                            "distribution changed during rebuild: " + copy.Distribution);
                    }

                    var installed = InstallFreshAsher(layout.GameCopyPath);
                    if (!installed.Success)
                    {
                        Cleanup(layout.Root);
                        return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath,
                            "rebuild fresh install failed: " + installed.ErrorMessage);
                    }
                    var exeError = VerifyInstalledOriginalExecutable(layout.GameCopyPath, copy.EntryHash);
                    if (exeError != null)
                    {
                        Cleanup(layout.Root);
                        return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath, exeError);
                    }
                    if (SourceChangedSince(sourcePath, next.SourceFingerprint))
                    {
                        Cleanup(layout.Root);
                        return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath,
                            "source changed during rebuild");
                    }

                    next.CriticalHashes = CaptureCriticalHashes(layout.GameCopyPath);

                    var fullCheck = new FullCopyCheck();
                    var copyHashes = CaptureWorkingCopyHashes(layout.GameCopyPath, fullCheck);
                    next.FileCount = fullCheck.FilesChecked;
                    next.ByteCount = fullCheck.BytesChecked;
                    WriteHashManifest(Path.Combine(layout.Root, "hashes.txt"), copyHashes);
                    next.HashManifestVersion = 1;
                    next.Status = StatusReady;
                    next.LastError = string.Empty;

                    // Reference swap last: the previous profile stays active until this succeeds.
                    var persisted = _settings.Load();
                    persisted.StagingProfiles ??= new List<StagingProfile>();
                    var previousStates = persisted.StagingProfiles
                        .Where(p => string.Equals(p.SourceInstallationId, next.SourceInstallationId, StringComparison.Ordinal))
                        .Select(p => new { Profile = p, p.IsActive })
                        .ToList();
                    foreach (var state in previousStates) state.Profile.IsActive = false;

                    persisted.StagingProfiles.Add(next);
                    try
                    {
                        _settings.Save(persisted, writeGameplayConfig: false);
                    }
                    catch (Exception ex)
                    {
                        // Roll back the in-memory reference changes; the old profile stays active.
                        persisted.StagingProfiles.Remove(next);
                        foreach (var state in previousStates) state.Profile.IsActive = state.IsActive;
                        Cleanup(layout.Root);
                        return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath,
                            "rebuild reference swap failed: " + ex.GetType().Name + ": " + ex.Message);
                    }

                    WriteProfileManifest(next);
                    return next;
                }
                catch (Exception ex)
                {
                    Cleanup(layout.Root);
                    return FailedProfile(string.Empty, previous.SourceInstallationId, sourcePath,
                        ex.GetType().Name + ": " + ex.Message);
                }
        }

        private OperationResult InstallFreshAsher(string workingCopyPath)
        {
            if (_installer == null)
                return OperationResult.Failed("Fresh staging installer is not configured.");

            var result = _installer.InstallAsync(
                new GameFolderInfo
                {
                    Path = workingCopyPath,
                    IsValid = true,
                    Source = "staging"
                },
                new Progress<InstallationProgress>(_ => { })).GetAwaiter().GetResult();
            if (result.Success)
                return OperationResult.Succeeded();
            return OperationResult.Failed(result.Message ?? "Asher installation failed.");
        }

        private string? VerifyInstalledOriginalExecutable(string workingCopyPath, string? expectedHash)
        {
            if (!_platform.UsesLauncherSwap || string.IsNullOrWhiteSpace(_platform.RealGameExecutableName))
                return null;

            var realExePath = Path.Combine(workingCopyPath, _platform.RealGameExecutableName);
            if (!File.Exists(realExePath))
                return "Fresh install did not preserve the original game executable.";

            if (!string.IsNullOrWhiteSpace(expectedHash)
                && !string.Equals(Hash(realExePath), expectedHash, StringComparison.OrdinalIgnoreCase))
                return "Fresh install changed the preserved original game executable.";
            return null;
        }

        private static bool SourceChangedSince(string sourcePath, string expectedFingerprint) =>
            !string.Equals(CaptureSource(sourcePath).Fingerprint, expectedFingerprint, StringComparison.OrdinalIgnoreCase);

        private static void Cleanup(string root)
        {
            try
            {
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
            catch
            {
            }
        }

        public StagingValidation Validate(string stagingId, bool full = false)
        {
            if (!_gate.TryEnter())
            {
                return new StagingValidation
                {
                    StagingId = stagingId,
                    Status = StatusFailed,
                    Message = "another staging operation is already running",
                    FullValidation = full,
                    CheckedAtUtc = DateTime.UtcNow
                };
            }

            try
            {
                return ValidateCore(stagingId, full);
            }
            finally
            {
                _gate.Exit();
            }
        }

        private StagingValidation ValidateCore(string stagingId, bool full)
        {
            var profile = ReloadProfile(stagingId);
            if (profile == null)
            {
                return new StagingValidation
                {
                    StagingId = stagingId,
                    Status = "missing",
                    Message = "Staging profile not found.",
                    FullValidation = full,
                    CheckedAtUtc = DateTime.UtcNow
                };
            }

            var validation = new StagingValidation
            {
                StagingId = stagingId,
                CheckedAtUtc = DateTime.UtcNow,
                CopyIntact = false,
                SourceChanged = false,
                FullValidation = full
            };

            if (!Directory.Exists(profile.RootPath) || !Directory.Exists(profile.WorkingCopyPath))
            {
                validation.Status = StatusIncomplete;
                validation.Message = "Staging directory or working copy is missing.";
                return PersistValidation(profile, validation);
            }

            foreach (var relative in CriticalTargets(profile))
            {
                var path = Path.Combine(profile.WorkingCopyPath, relative);
                if (!File.Exists(path))
                {
                    validation.Status = StatusIncomplete;
                    validation.Message = "Working copy is missing " + relative + ".";
                    return PersistValidation(profile, validation);
                }

                var expected = profile.CriticalHashes != null && profile.CriticalHashes.TryGetValue(relative, out var value)
                    ? value
                    : null;
                if (!string.IsNullOrEmpty(expected) && !string.Equals(expected, Hash(path), StringComparison.OrdinalIgnoreCase))
                {
                    validation.Status = StatusCorrupted;
                    validation.Message = "Working copy file was modified: " + relative + ".";
                    return PersistValidation(profile, validation);
                }
            }

            validation.CopyIntact = true;

            if (full)
            {
                var watched = System.Diagnostics.Stopwatch.StartNew();
                var fullResult = ValidateFullCopy(profile);
                watched.Stop();
                validation.DurationMs = watched.ElapsedMilliseconds;
                validation.FilesChecked = fullResult.FilesChecked;
                validation.BytesChecked = fullResult.BytesChecked;
                profile.LastFullValidationUtc = validation.CheckedAtUtc;

                if (!fullResult.Success)
                {
                    validation.CopyIntact = false;
                    validation.Status = fullResult.Incomplete ? StatusIncomplete : StatusCorrupted;
                    validation.Message = fullResult.Message;
                    return PersistValidation(profile, validation);
                }

                if (fullResult.BaselineCreated)
                {
                    validation.Diagnosis = "hash baseline created from the working copy; ";
                }
            }

            if (!Directory.Exists(profile.SourcePath))
            {
                validation.Status = StatusFailed;
                validation.Message = "Source installation is no longer available.";
                return PersistValidation(profile, validation);
            }

            var source = CaptureSource(profile.SourcePath);
            validation.SourceChanged = !string.Equals(source.Fingerprint, profile.SourceFingerprint, StringComparison.OrdinalIgnoreCase);

            // One-time migration for profiles created before fingerprint policy v3 (which ignores
            // the old Asher install that fresh staging no longer copies). Only runs while intact.
            if (validation.SourceChanged
                && profile.FingerprintVersion < CurrentFingerprintVersion
                && validation.CopyIntact)
            {
                profile.SourceFingerprint = source.Fingerprint;
                profile.SourceFileCount = source.FileCount;
                profile.SourceByteCount = source.ByteCount;
                profile.FingerprintVersion = CurrentFingerprintVersion;
                validation.SourceChanged = false;
                validation.Diagnosis = "fingerprint policy migrated to v" + CurrentFingerprintVersion + "; " + validation.Diagnosis;
                profile.LastError = string.Empty;
            }

            validation.Diagnosis +=
                "source files " + profile.SourceFileCount + " -> " + source.FileCount +
                ", bytes " + profile.SourceByteCount + " -> " + source.ByteCount +
                ", fingerprint " + (validation.SourceChanged ? "changed" : "unchanged");

            validation.Status = validation.SourceChanged ? StatusOutdated : StatusReady;
            validation.Message = validation.SourceChanged
                ? "The source game files changed since this staging was created."
                : "Staging is ready and matches the source game files.";
            return PersistValidation(profile, validation);
        }

        /// <summary>Resolves the profile root for the operating system folder action.</summary>
        public OperationResult ResolveFolder(string stagingId, out string path)
        {
            path = string.Empty;
            var profile = ReloadProfile(stagingId);
            if (profile == null) return OperationResult.Failed("Staging profile not found.");

            try
            {
                var root = StagingPaths.RequireAbsolute(profile.RootPath, "staging root");
                var stagingRoot = StagingPaths.RequireAbsolute(
                    Path.GetDirectoryName(Path.GetDirectoryName(root)!)!, "staging root");
                if (!StagingPaths.IsUnder(stagingRoot, root) || string.Equals(stagingRoot, root, StringComparison.OrdinalIgnoreCase))
                    return OperationResult.Failed("Staging root escapes the validated staging directory.");

                if (!Directory.Exists(root)) return OperationResult.Failed("Staging folder is missing.");
                if (profile.Status == StatusIncomplete || profile.Status == StatusFailed)
                    return OperationResult.Failed("Staging folder is not usable in its current state.");

                var reparse = new WindowsPathInspector().FindReparsePoint(root);
                if (reparse != null) return OperationResult.Failed("Staging folder contains a reparse point.");

                path = root;
                return OperationResult.Succeeded();
            }
            catch (StagingPathException ex)
            {
                return OperationResult.Failed(ex.Message);
            }
        }

        public StagingValidation Refresh(string stagingId)
        {
            // Diagnosis only: never touches the working copy, never merges or overwrites.
            return Validate(stagingId, full: false);
        }

        public static bool IsLaunchableStatus(string status) =>
            string.Equals(status, StatusReady, StringComparison.Ordinal)
            || string.Equals(status, StatusOutdated, StringComparison.Ordinal);

        public OperationResult ResolveLaunch(string stagingId, out string workingCopyPath, out string savesPath)
        {
            workingCopyPath = string.Empty;
            savesPath = string.Empty;
            var profile = ReloadProfile(stagingId);
            if (profile == null)
                return OperationResult.Failed("Staging profile not found.");
            return ResolveLaunchProfile(profile, out workingCopyPath, out savesPath);
        }

        private OperationResult ResolveLaunchProfile(
            StagingProfile profile,
            out string workingCopyPath,
            out string savesPath)
        {
            workingCopyPath = string.Empty;
            savesPath = string.Empty;
            if (!IsLaunchableStatus(profile.Status))
                return OperationResult.Failed("Staging profile is not ready to launch (" + profile.Status + ").");

            try
            {
                var root = StagingPaths.RequireAbsolute(profile.RootPath, "staging root");
                var stagingRoot = StagingPaths.RequireAbsolute(
                    Path.GetDirectoryName(Path.GetDirectoryName(root)!)!, "staging root");
                if (!StagingPaths.IsUnder(stagingRoot, root)
                    || string.Equals(stagingRoot, root, StringComparison.OrdinalIgnoreCase))
                    return OperationResult.Failed("Staging root escapes the validated staging directory.");

                var workingCopy = StagingPaths.RequireAbsolute(profile.WorkingCopyPath, "working copy");
                var saves = StagingPaths.RequireAbsolute(profile.SavesPath, "staging saves");
                if (!StagingPaths.IsUnder(root, workingCopy)
                    || string.Equals(root, workingCopy, StringComparison.OrdinalIgnoreCase))
                    return OperationResult.Failed("Staging working copy escapes the validated staging directory.");
                if (!StagingPaths.IsUnder(root, saves)
                    || string.Equals(root, saves, StringComparison.OrdinalIgnoreCase))
                    return OperationResult.Failed("Staging saves folder escapes the validated staging directory.");

                if (!Directory.Exists(workingCopy))
                    return OperationResult.Failed("Staging working copy is missing.");
                if (!File.Exists(Path.Combine(workingCopy, _platform.GameExecutableName)))
                    return OperationResult.Failed("Staging working copy executable is missing.");
                if (!Directory.Exists(saves))
                    return OperationResult.Failed("Staging saves folder is missing.");

                var reparse = new WindowsPathInspector().FindReparsePoint(root);
                if (reparse != null)
                    return OperationResult.Failed("Staging folder contains a reparse point.");

                workingCopyPath = workingCopy;
                savesPath = saves;
                return OperationResult.Succeeded();
            }
            catch (StagingPathException ex)
            {
                return OperationResult.Failed(ex.Message);
            }
        }

        public bool IsSessionActive()
        {
            if (_sessionActiveProbe != null) return _sessionActiveProbe();
            try
            {
                using (var mutex = System.Threading.Mutex.OpenExisting(NamedMutexSessionLock.DefaultName))
                {
                    return true;
                }
            }
            catch (System.Threading.WaitHandleCannotBeOpenedException)
            {
                return false;
            }
            catch
            {
                return true; // unknown: treat as active so removal stays blocked
            }
        }

        public OperationResult Remove(string stagingId, bool confirmed, bool preserveSaves)
        {
            if (!_gate.TryEnter())
                return OperationResult.Failed("another staging operation is already running");

            try
            {
                return RemoveCore(stagingId, confirmed, preserveSaves);
            }
            finally
            {
                _gate.Exit();
            }
        }

        private OperationResult RemoveCore(string stagingId, bool confirmed, bool preserveSaves)
        {
            var profile = ReloadProfile(stagingId);
            if (profile == null) return OperationResult.Failed("Staging profile not found.");

            if (!confirmed) return OperationResult.Failed("Removal requires explicit confirmation.");
            if (!preserveSaves)
                return OperationResult.Failed(
                    "Removal is blocked until the staging save preservation policy is decided (preserveSaves=true is required).");
            if (IsSessionActive())
                return OperationResult.Failed("Removal is blocked while a staging session is active.");

            string root;
            try
            {
                root = StagingPaths.RequireAbsolute(profile.RootPath, "staging root");
                var stagingRoot = StagingPaths.RequireAbsolute(Path.GetDirectoryName(Path.GetDirectoryName(root)!)!, "staging root");
                if (!StagingPaths.IsUnder(stagingRoot, root))
                    return OperationResult.Failed("Staging root escapes the validated staging directory.");
            }
            catch (StagingPathException ex)
            {
                return OperationResult.Failed(ex.Message);
            }

            try
            {
                if (Directory.Exists(Path.Combine(root, "saves")))
                {
                    var export = Path.Combine(
                        Path.GetDirectoryName(Path.GetDirectoryName(root)!)!,
                        "exports",
                        profile.Id + "-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
                    Directory.CreateDirectory(export);
                    CopyDirectory(Path.Combine(root, "saves"), Path.Combine(export, "saves"));
                }

                if (Directory.Exists(root)) Directory.Delete(root, true);

                var settings = _settings.Load();
                var removedActive = settings.StagingProfiles?.Any(
                    p => string.Equals(p.Id, stagingId, StringComparison.Ordinal) && p.IsActive) ?? false;
                var removed = settings.StagingProfiles?.RemoveAll(
                    p => string.Equals(p.Id, stagingId, StringComparison.Ordinal)) ?? 0;
                if (removed > 0 && removedActive && !settings.StagingProfiles!.Any(
                        p => string.Equals(p.SourceInstallationId, profile.SourceInstallationId, StringComparison.Ordinal)
                             && p.IsActive))
                {
                    var replacement = settings.StagingProfiles!
                        .Where(p => string.Equals(p.SourceInstallationId, profile.SourceInstallationId, StringComparison.Ordinal))
                        .OrderByDescending(p => p.CreatedAtUtc)
                        .FirstOrDefault();
                    if (replacement != null) replacement.IsActive = true;
                }
                _settings.Save(settings, writeGameplayConfig: false);
                return OperationResult.Succeeded();
            }
            catch (Exception ex)
            {
                return OperationResult.Failed(ex.GetType().Name + ": " + ex.Message);
            }
        }

        // ------------------------------------------------------------- helpers

        private sealed class FullCopyCheck
        {
            public bool Success;
            public bool Incomplete;
            public bool BaselineCreated;
            public string Message = string.Empty;
            public int FilesChecked;
            public long BytesChecked;
        }

        private FullCopyCheck ValidateFullCopy(StagingProfile profile)
        {
            var check = new FullCopyCheck();
            try
            {
                var actual = CaptureWorkingCopyHashes(profile.WorkingCopyPath, check);
                var manifestPath = Path.Combine(profile.RootPath, "hashes.txt");
                var expected = ReadHashManifest(manifestPath);

                if (expected.Count == 0)
                {
                    // Legacy profiles (or a deleted manifest) get a baseline from the working copy.
                    // Fresh staging intentionally contains the current build's Asher files, which
                    // differ from the original GOG installation, so comparing them to source would
                    // be wrong.
                    WriteHashManifest(manifestPath, actual);
                    profile.HashManifestVersion = 1;
                    check.BaselineCreated = true;
                    check.Success = true;
                    check.Message = "hash baseline created";
                    return check;
                }

                var missing = expected.Keys.Where(k => !actual.ContainsKey(k)).ToList();
                var extra = actual.Keys.Where(k => !expected.ContainsKey(k)).ToList();
                var changed = expected.Keys
                    .Where(k => actual.ContainsKey(k) && !string.Equals(expected[k], actual[k], StringComparison.OrdinalIgnoreCase))
                    .ToList();

                if (missing.Count > 0)
                {
                    check.Incomplete = true;
                    check.Message = "Working copy files are missing: " + Describe(missing);
                    return check;
                }
                if (extra.Count > 0)
                {
                    check.Message = "Working copy has unexpected files: " + Describe(extra);
                    return check;
                }
                if (changed.Count > 0)
                {
                    check.Message = "Working copy files were modified: " + Describe(changed);
                    return check;
                }

                check.Success = true;
                check.Message = "full integrity ok";
                return check;
            }
            catch (Exception ex)
            {
                check.Message = ex.GetType().Name + ": " + ex.Message;
                return check;
            }
        }

        private static string Describe(IEnumerable<string> values)
        {
            var list = values.Take(3).ToList();
            var text = string.Join(", ", list);
            return values.Count() > list.Count ? text + " (+" + (values.Count() - list.Count) + ")" : text;
        }

        private static Dictionary<string, string> CaptureWorkingCopyHashes(string root, FullCopyCheck check)
        {
            var hashes = new ConcurrentDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            long filesChecked = 0;
            long bytesChecked = 0;
            var files = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).ToArray();
            Parallel.ForEach(files, file =>
            {
                var attributes = File.GetAttributes(file);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("reparse point inside working copy: " + file);
                var relative = file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar).Replace('\\', '/');
                // Logs, config, cache and backups are written while the staging copy runs.
                if (IsExcluded(relative, WorkingCopyExclusions)) return;
                hashes[relative] = Hash(file);
                Interlocked.Increment(ref filesChecked);
                Interlocked.Add(ref bytesChecked, new FileInfo(file).Length);
            });
            check.FilesChecked = (int)filesChecked;
            check.BytesChecked = bytesChecked;
            return new Dictionary<string, string>(hashes, StringComparer.OrdinalIgnoreCase);
        }

        private static Dictionary<string, string> ReadHashManifest(string path)
        {
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return hashes;
            foreach (var line in File.ReadAllLines(path))
            {
                if (string.IsNullOrWhiteSpace(line)
                    || line.StartsWith("#", StringComparison.Ordinal)
                    || line.StartsWith("version=", StringComparison.OrdinalIgnoreCase)) continue;
                var separator = line.LastIndexOf('=');
                if (separator <= 0) continue;
                hashes[line.Substring(0, separator)] = line.Substring(separator + 1);
            }
            return hashes;
        }

        private static void WriteHashManifest(string path, Dictionary<string, string> hashes)
        {
            var lines = new List<string> { "# sha256 per file (relative to the working copy)", "version=1" };
            foreach (var pair in hashes.OrderBy(p => p.Key, StringComparer.Ordinal))
                lines.Add(pair.Key + "=" + pair.Value);
            File.WriteAllLines(path, lines);
        }

        private static IEnumerable<string> CriticalTargets(StagingProfile profile)
        {
            yield return "DustAET.real.exe";
            foreach (var relative in CriticalRelativePaths) yield return relative.Replace('/', Path.DirectorySeparatorChar);
        }

        private static string Hash(string path)
        {
            return SeedService.Hash(path);
        }

        private static Dictionary<string, string> CaptureCriticalHashes(string workingCopy)
        {
            var hashes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var targets = new List<string> { "DustAET.real.exe" };
            targets.AddRange(CriticalRelativePaths);
            foreach (var relative in targets)
            {
                var path = Path.Combine(workingCopy, relative.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(path)) hashes[relative.Replace('/', Path.DirectorySeparatorChar)] = Hash(path);
            }
            return hashes;
        }

        private sealed class SourceSnapshot
        {
            public string Fingerprint = string.Empty;
            public int FileCount;
            public long ByteCount;
        }

        private static SourceSnapshot CaptureSource(string source)
        {
            var snapshot = new SourceSnapshot();
            var lines = new List<string>();
            foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                var relative = file.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar);
                if (IsExcluded(relative, SourceFingerprintExclusions)) continue;
                var info = new FileInfo(file);
                snapshot.FileCount++;
                snapshot.ByteCount += info.Length;
                lines.Add(relative + "|" + info.Length + "|" + info.LastWriteTimeUtc.Ticks);
            }

            lines.Sort(StringComparer.Ordinal);
            using (var sha = System.Security.Cryptography.SHA256.Create())
            {
                var payload = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", lines));
                snapshot.Fingerprint = Convert.ToHexString(sha.ComputeHash(payload)).ToLowerInvariant();
            }
            return snapshot;
        }

        private static bool IsExcluded(string relative, string[] exclusions)
        {
            var normalized = relative.Replace('\\', '/');
            foreach (var exclusion in exclusions)
            {
                if (string.Equals(normalized, exclusion, StringComparison.OrdinalIgnoreCase)) return true;
                if (normalized.StartsWith(exclusion + "/", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private StagingValidation PersistValidation(StagingProfile profile, StagingValidation validation)
        {
            profile.Status = validation.Status == StatusReady ? StatusReady : validation.Status;
            profile.LastValidatedAtUtc = validation.CheckedAtUtc;
            profile.LastError = validation.Status == StatusReady ? string.Empty : validation.Message;
            SaveProfile(profile);
            return validation;
        }

        private StagingProfile? ReloadProfile(string stagingId)
        {
            var settings = _settings.Load();
            return settings.StagingProfiles?.FirstOrDefault(p => string.Equals(p.Id, stagingId, StringComparison.Ordinal));
        }

        private static StagingProfile FailedProfile(string id, string installationId, string sourcePath, string error)
        {
            return new StagingProfile
            {
                Id = id,
                SourceInstallationId = installationId,
                SourcePath = sourcePath,
                Status = StatusFailed,
                LastError = error,
                CreatedAtUtc = DateTime.UtcNow,
                LastValidatedAtUtc = DateTime.UtcNow,
                ExecutionEnabled = false
            };
        }

        private StagingProfile MarkFailed(StagingProfile profile, string error)
        {
            profile.Status = StatusFailed;
            profile.LastError = error;
            profile.LastValidatedAtUtc = DateTime.UtcNow;
            SaveProfile(profile);
            return profile;
        }

        private static void WriteProfileManifest(StagingProfile profile)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(profile.RootPath) || !Directory.Exists(profile.RootPath)) return;
                var manifest = new SessionManifest();
                manifest.Set("kind", "staging-profile");
                manifest.Set("id", profile.Id);
                manifest.Set("display_name", profile.DisplayName);
                manifest.Set("source_installation_id", profile.SourceInstallationId);
                manifest.Set("source", profile.SourcePath);
                manifest.Set("root", profile.RootPath);
                manifest.Set("working_copy", profile.WorkingCopyPath);
                manifest.Set("saves", profile.SavesPath);
                manifest.Set("status", profile.Status);
                manifest.Set("source_fingerprint", profile.SourceFingerprint);
                manifest.Set("fingerprint_version", profile.FingerprintVersion.ToString(System.Globalization.CultureInfo.InvariantCulture));
                manifest.Set("files", profile.FileCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                manifest.Set("bytes", profile.ByteCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                manifest.Set("execution_enabled", "false");
                manifest.Set("last_error", profile.LastError);
                manifest.Set("created_utc", profile.CreatedAtUtc.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
                manifest.Set("last_validated_utc", profile.LastValidatedAtUtc.ToString("o", System.Globalization.CultureInfo.InvariantCulture));
                manifest.Save(Path.Combine(profile.RootPath, "profile.txt"));
            }
            catch
            {
            }
        }

        private void AddProfile(AsherSettings settings, StagingProfile profile)
        {
            settings.StagingProfiles ??= new List<StagingProfile>();
            foreach (var existing in settings.StagingProfiles.Where(
                         p => string.Equals(p.SourceInstallationId, profile.SourceInstallationId, StringComparison.Ordinal)))
            {
                existing.IsActive = false;
            }
            profile.IsActive = true;
            settings.StagingProfiles.Add(profile);
            _settings.Save(settings, writeGameplayConfig: false);
        }

        /// <summary>
        /// User-facing profile name; never used to build a path. Duplicate names get a numeric suffix.
        /// </summary>
        private static string NormalizeDisplayName(
            AsherSettings settings,
            string installationId,
            string? requested)
        {
            var fallback = "Staging " + ((settings.StagingProfiles?.Count(
                p => string.Equals(p.SourceInstallationId, installationId, StringComparison.Ordinal)) ?? 0) + 1);
            var name = (requested ?? string.Empty).Trim();
            if (name.Length > 80) name = name.Substring(0, 80).Trim();
            if (name.Length == 0) name = fallback;

            var used = new HashSet<string>(
                (settings.StagingProfiles ?? new List<StagingProfile>())
                    .Where(p => string.Equals(p.SourceInstallationId, installationId, StringComparison.Ordinal))
                    .Select(p => p.DisplayName),
                StringComparer.OrdinalIgnoreCase);
            if (!used.Contains(name)) return name;

            for (var suffix = 2; ; suffix++)
            {
                var candidate = name + " (" + suffix + ")";
                if (!used.Contains(candidate)) return candidate;
            }
        }

        private void SaveProfile(StagingProfile profile)
        {
            WriteProfileManifest(profile);
            var settings = _settings.Load();
            settings.StagingProfiles ??= new List<StagingProfile>();
            var index = settings.StagingProfiles.FindIndex(p => string.Equals(p.Id, profile.Id, StringComparison.Ordinal));
            if (index >= 0) settings.StagingProfiles[index] = profile;
            else settings.StagingProfiles.Add(profile);
            _settings.Save(settings, writeGameplayConfig: false);
        }

        private static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var directory in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
                Directory.CreateDirectory(Path.Combine(destination, directory.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar)));
            foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(destination, file.Substring(source.Length).TrimStart(Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target, true);
            }
        }

        private sealed class NullLog : IStagingLog
        {
            public void Info(string message) { }
            public void Warn(string message) { }
            public void Error(string message) { }
        }
    }
}










