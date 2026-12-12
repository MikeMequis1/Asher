using Asher.Services.Application.Contracts;

namespace Asher.Services.Application
{
    /// <summary>
    /// In-process application boundary for frontends. Delegates to internal services.
    /// </summary>
    public interface IAsherApplication
    {
        ApplicationSettingsDto GetSettings();
        void SaveSettings(ApplicationSettingsDto settings);
        ShortcutValidationDto ValidateFullscreenShortcut(string shortcut);

        ApplicationMode GetApplicationMode();

        PlatformInfoDto GetPlatformInfo();

        ManagerLogDirectoryDto GetManagerLogDirectory();

        GameFolderDto DetectGameFolder();
        GameFolderDto GetGameFolderInfo(string folderPath);
        string? ResolveGameFolderPath();
        IReadOnlyList<GameInstallationDto> GetInstallations();
        IReadOnlyList<GameInstallationDto> ScanInstallations();
        OperationResult AddInstallation(string folderPath);
        OperationResult RemoveInstallation(string installationId);
        OperationResult SetActiveInstallation(string installationId);
        bool IsGameInstalled(string? gameFolderPath = null);
        bool HasRestorableBackup(string? gameFolderPath = null);
        string DescribeInstallState(string? gameFolderPath = null);
        InstallStateDto GetInstallState(string? gameFolderPath = null);

        IReadOnlyList<StagingProfileDto> GetStagingProfiles(string? installationId = null);
        StagingEligibilityDto CanCreateStaging(string installationId);
        StagingProfileDto CreateStaging(string installationId, string? stagingRoot = null);
        StagingProfileDto RebuildStaging(string stagingId);
        StagingValidationDto ValidateStaging(string stagingId, bool full = false);
        StagingFolderDto ResolveStagingFolder(string stagingId);
        StagingValidationDto RefreshStaging(string stagingId);
        OperationResult RemoveStaging(string stagingId, bool confirmed, bool preserveSaves);

        Task<IReadOnlyList<ManagedModDto>> GetModsAsync(CancellationToken cancellationToken = default);
        Task<OperationResult> SetModEnabledAsync(
            string modFileName,
            bool enabled,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<OptInModuleDto>> GetOptInModulesAsync(CancellationToken cancellationToken = default);
        Task<ModuleInstallResultDto> InstallModuleAsync(
            string moduleId,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ContentReplacementDto>> GetContentReplacementsAsync(
            CancellationToken cancellationToken = default);

        Task<AudioManagerStateDto> GetAudioManagerStateAsync(
            CancellationToken cancellationToken = default);

        Task<AudioManagerResultDto> ImportAudioReplacementAsync(
            string cue,
            string sourceFilePath,
            CancellationToken cancellationToken = default);

        Task<AudioManagerResultDto> RemoveAudioReplacementAsync(
            string cue,
            CancellationToken cancellationToken = default);

        Task<AudioManagerResultDto> SetAudioReplacementGainAsync(
            string cue,
            double gainDb,
            CancellationToken cancellationToken = default);

        Task<AudioFileInfoDto> InspectAudioFileAsync(
            string sourceFilePath,
            CancellationToken cancellationToken = default);

        Task<OperationResult> AddContentReplacementAsync(
            string target,
            string sourceFilePath,
            CancellationToken cancellationToken = default);

        Task<OperationResult> UpdateContentReplacementAsync(
            string originalTarget,
            string target,
            string? sourceFilePath,
            bool enabled,
            CancellationToken cancellationToken = default);

        Task<OperationResult> RemoveContentReplacementAsync(
            string target,
            CancellationToken cancellationToken = default);

        Task<OperationResult> SetContentReplacementEnabledAsync(
            string target,
            bool enabled,
            CancellationToken cancellationToken = default);

        Task<InstallationResultDto> InstallAsync(
            GameFolderDto gameInfo,
            IProgress<InstallationProgressDto>? progress = null,
            CancellationToken cancellationToken = default);

        Task<InstallationResultDto> UninstallAsync(
            string? gameFolderPath = null,
            IProgress<InstallationProgressDto>? progress = null,
            CancellationToken cancellationToken = default);

        OperationResult LaunchGame();

        void MarkInstalled(string gameFolderPath, string gameVersion);

        void MarkUninstalled(string? gameFolderPath = null);
    }
}


