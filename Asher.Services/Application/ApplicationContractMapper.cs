using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Platform;
using Asher.Services.Application.Contracts;
using Asher.Services.Staging;

namespace Asher.Services.Application
{
    internal static class ApplicationContractMapper
    {
        public static PlatformInfoDto ToDto(IPlatformInfo platform) => new()
        {
            Kind = platform.Kind.ToString().ToLowerInvariant(),
            GameExecutableName = platform.GameExecutableName,
            RealGameExecutableName = platform.RealGameExecutableName,
            LauncherExecutableName = platform.LauncherExecutableName,
            BootstrapLibraryName = platform.BootstrapLibraryName,
            UsesLauncherSwap = platform.UsesLauncherSwap,
            SupportsRecoveryHelper = platform.SupportsRecoveryHelper,
            DefaultGameFolderName = platform.DefaultGameFolderName
        };

        public static ApplicationSettingsDto ToDto(AsherSettings settings) => new()
        {
            GameFolderPath = settings.GameFolderPath,
            IsInstalled = settings.IsInstalled,
            InstallationDate = settings.InstallationDate,
            GameVersion = settings.GameVersion,
            FirstRun = settings.FirstRun,
            Language = settings.Language,
            AutoLaunchEnabled = settings.AutoLaunchEnabled,
            BackupEnabled = settings.BackupEnabled,
            Theme = settings.Theme,
            CheckForUpdatesEnabled = settings.CheckForUpdatesEnabled,
            GameLanguage = settings.GameLanguage,
            GameLanguageEnabled = settings.GameLanguageEnabled,
            FullscreenShortcut = settings.FullscreenShortcut,
            FullscreenShortcutEnabled = settings.FullscreenShortcutEnabled,
            StagingRootPath = settings.StagingRootPath,
            RichPresenceEnabled = settings.RichPresenceEnabled,
            RichPresencePreset = settings.RichPresencePreset,
            RichPresenceShowRegion = settings.RichPresenceShowRegion,
            RichPresenceShowLevel = settings.RichPresenceShowLevel,
            RichPresenceShowProgress = settings.RichPresenceShowProgress,
            RichPresenceShowGold = settings.RichPresenceShowGold,
            RichPresenceShowQuests = settings.RichPresenceShowQuests,
            RichPresenceShowTimer = settings.RichPresenceShowTimer
        };

        public static AsherSettings ToCore(ApplicationSettingsDto dto) => new()
        {
            GameFolderPath = dto.GameFolderPath,
            IsInstalled = dto.IsInstalled,
            InstallationDate = dto.InstallationDate,
            GameVersion = dto.GameVersion,
            FirstRun = dto.FirstRun,
            Language = dto.Language,
            AutoLaunchEnabled = dto.AutoLaunchEnabled,
            BackupEnabled = dto.BackupEnabled,
            Theme = dto.Theme,
            CheckForUpdatesEnabled = dto.CheckForUpdatesEnabled,
            GameLanguage = dto.GameLanguage,
            GameLanguageEnabled = dto.GameLanguageEnabled,
            FullscreenShortcut = dto.FullscreenShortcut,
            FullscreenShortcutEnabled = dto.FullscreenShortcutEnabled,
            StagingRootPath = dto.StagingRootPath,
            RichPresenceEnabled = dto.RichPresenceEnabled,
            RichPresencePreset = dto.RichPresencePreset,
            RichPresenceShowRegion = dto.RichPresenceShowRegion,
            RichPresenceShowLevel = dto.RichPresenceShowLevel,
            RichPresenceShowProgress = dto.RichPresenceShowProgress,
            RichPresenceShowGold = dto.RichPresenceShowGold,
            RichPresenceShowQuests = dto.RichPresenceShowQuests,
            RichPresenceShowTimer = dto.RichPresenceShowTimer
        };

        public static StagingProfileDto ToDto(StagingProfile profile) => new()
        {
            Id = profile.Id,
            DisplayName = profile.DisplayName,
            SourceInstallationId = profile.SourceInstallationId,
            SourcePath = profile.SourcePath,
            SourceDistribution = profile.SourceDistribution,
            RootPath = profile.RootPath,
            WorkingCopyPath = profile.WorkingCopyPath,
            SavesPath = profile.SavesPath,
            Status = profile.Status,
            SourceFingerprint = profile.SourceFingerprint,
            FileCount = profile.FileCount,
            ByteCount = profile.ByteCount,
            CreatedAtUtc = profile.CreatedAtUtc,
            LastValidatedAtUtc = profile.LastValidatedAtUtc,
            LastError = profile.LastError,
            ExecutionEnabled = false,
            CanLaunch = StagingService.IsLaunchableStatus(profile.Status),
            IsActive = profile.IsActive
        };

        public static StagingEligibilityDto ToDto(StagingEligibility eligibility) => new()
        {
            CanCreate = eligibility.CanCreate,
            ReasonCode = eligibility.ReasonCode,
            Reason = eligibility.Reason
        };

        public static StagingValidationDto ToDto(StagingValidation validation) => new()
        {
            StagingId = validation.StagingId,
            Status = validation.Status,
            SourceChanged = validation.SourceChanged,
            CopyIntact = validation.CopyIntact,
            Message = validation.Message,
            Diagnosis = validation.Diagnosis,
            CheckedAtUtc = validation.CheckedAtUtc,
            ExecutionEnabled = false,
            FullValidation = validation.FullValidation,
            DurationMs = validation.DurationMs,
            FilesChecked = validation.FilesChecked,
            BytesChecked = validation.BytesChecked
        };

        public static StagingFolderDto ToDto(bool success, string path, string error) => new()
        {
            Success = success,
            Path = path ?? string.Empty,
            ErrorMessage = error ?? string.Empty
        };

        public static GameFolderDto ToDto(GameFolderInfo info) => new()
        {
            Path = info.Path ?? string.Empty,
            Version = info.Version ?? string.Empty,
            IsValid = info.IsValid,
            Source = info.Source ?? string.Empty
        };

        public static GameFolderInfo ToCore(GameFolderDto dto) => new()
        {
            Path = dto.Path,
            Version = dto.Version,
            IsValid = dto.IsValid,
            Source = dto.Source
        };

        public static GameInstallationDto ToDto(GameInstallationInfo info) => new()
        {
            Id = info.Installation.Id,
            DisplayName = info.Installation.DisplayName,
            Path = info.Installation.Path,
            Distribution = info.Installation.Distribution,
            Version = info.Installation.Version,
            AddedAtUtc = info.Installation.AddedAtUtc,
            IsActive = info.IsActive,
            Availability = ToCamelCase(info.Availability.ToString()),
            AsherInstalled = info.AsherInstalled,
            CanUninstall = info.CanUninstall,
            CanRestore = info.CanRestore,
            AsherState = info.Installation.AsherState ?? "notInstalled",
            AsherVersion = info.Installation.AsherVersion ?? string.Empty
        };

        public static ManagedModDto ToDto(ManagedModInfo mod) => new()
        {
            FileName = mod.FileName,
            Name = mod.Name,
            Description = mod.Description,
            IsEnabled = mod.IsEnabled,
            ModuleId = mod.ModuleId,
            State = mod.State,
            ReasonCode = mod.ReasonCode,
            Reason = mod.Reason,
            AssemblyName = mod.AssemblyName,
            Version = mod.Version
        };

        public static PendingUninstallDto ToDto(PendingCompleteUninstall pending) => new()
        {
            OperationId = pending.OperationId,
            InstallationId = pending.InstallationId,
            GameFolderPath = pending.GameFolderPath,
            DisplayName = pending.DisplayName,
            State = pending.State,
            FailedStage = pending.FailedStage,
            LastError = pending.LastError,
            RemovedItems = pending.RemovedItems?.ToList() ?? new List<string>(),
            RemainingItems = pending.RemainingItems?.ToList() ?? new List<string>(),
            StartedAtUtc = pending.StartedAtUtc,
            UpdatedAtUtc = pending.UpdatedAtUtc,
            CanRetry = pending.CanRetry
        };

        public static InstallationResultDto ToDto(InstallationResult result) => new()
        {
            Success = result.Success,
            Message = result.Message,
            Details = result.Details ?? string.Empty,
            GameFolderPath = result.GameFolderPath,
            ErrorMessage = result.Error?.Message
        };

        public static InstallationProgressDto ToDto(InstallationProgress progress) => new()
        {
            Percentage = progress.Percentage,
            Message = progress.Message ?? string.Empty,
            Details = progress.Details ?? string.Empty,
            Code = progress.Code ?? string.Empty,
            Params = progress.Params ?? new Dictionary<string, string>()
        };

        public static InstallStateDto ToDto(InstallStateInfo info) => new()
        {
            State = ToCamelCase(info.State.ToString()),
            CanUninstall = info.CanUninstall,
            CanRestore = info.CanRestore,
            Marker = info.Marker ?? string.Empty
        };

        private static string ToCamelCase(string value) =>
            string.IsNullOrEmpty(value) ? value : char.ToLowerInvariant(value[0]) + value[1..];
    }
}



