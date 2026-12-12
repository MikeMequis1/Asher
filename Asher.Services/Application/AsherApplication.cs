using Asher.Core;
using Asher.Core.Models;
using Asher.Core.Shortcuts;
using Asher.Services;
using Asher.Services.Application.Contracts;
using Asher.Services.Hosting;
using Asher.Services.Implementations;
using Asher.Services.Staging;

namespace Asher.Services.Application
{
    public sealed class AsherApplication : IAsherApplication
    {
        private static readonly IProgress<InstallationProgress> NoProgress =
            new Progress<InstallationProgress>(_ => { });

        private readonly ApplicationServices _services;

        public AsherApplication(ApplicationServices services)
        {
            _services = services;
        }

        public ApplicationSettingsDto GetSettings() =>
            ApplicationContractMapper.ToDto(_services.Settings.Load());

        public void SaveSettings(ApplicationSettingsDto settings)
        {
            var current = _services.Settings.Load();
            var next = ApplicationContractMapper.ToCore(settings);
            next.Installations = current.Installations;
            next.ActiveInstallationId = current.ActiveInstallationId;
            // Staging profiles are owned by the staging service, not by this settings DTO.
            // Dropping them here orphans the on-disk copies and loses the registration.
            next.StagingProfiles = current.StagingProfiles;

            var shortcut = ShortcutPolicy.Validate(next.FullscreenShortcut);
            if (!shortcut.IsValid)
            {
                if (string.IsNullOrWhiteSpace(next.FullscreenShortcut) || !next.FullscreenShortcutEnabled)
                {
                    next.FullscreenShortcut = ShortcutPolicy.DefaultShortcut;
                }
                else
                {
                    throw new ArgumentException(shortcut.Reason);
                }
            }
            else
            {
                next.FullscreenShortcut = shortcut.Normalized;
            }

            // The active installation is owned by the catalog. Legacy GameFolderPath is an output
            // mirror only, so a stale renderer draft can never re-activate or re-add an entry.
            next.GameFolderPath = current.GameFolderPath;

            _services.Settings.Save(
                next,
                writeGameplayConfig: GameplayConfigWriter.HasGameplayChanges(current, next));
        }

        public ShortcutValidationDto ValidateFullscreenShortcut(string shortcut)
        {
            var result = ShortcutPolicy.Validate(shortcut);
            return new ShortcutValidationDto
            {
                IsValid = result.IsValid,
                Normalized = result.Normalized,
                Code = result.Code,
                Reason = result.Reason
            };
        }

        public ApplicationMode GetApplicationMode() =>
            _services.Installations.HasAnyUsableInstallation()
                ? ApplicationMode.Manager
                : ApplicationMode.InstallWizard;

        public PlatformInfoDto GetPlatformInfo() =>
            ApplicationContractMapper.ToDto(_services.Platform.Info);

        public GameFolderDto DetectGameFolder() =>
            ApplicationContractMapper.ToDto(_services.GameFolders.DetectGameFolder());

        public GameFolderDto GetGameFolderInfo(string folderPath) =>
            ApplicationContractMapper.ToDto(_services.GameFolders.GetInfo(folderPath));

        public string? ResolveGameFolderPath() => _services.Launch.ResolveGameFolderPath();

        public IReadOnlyList<GameInstallationDto> GetInstallations() =>
            _services.Installations.GetInstallations()
                .Select(ApplicationContractMapper.ToDto)
                .ToList();

        public IReadOnlyList<GameInstallationDto> ScanInstallations() =>
            _services.Installations.ScanInstallations()
                .Select(ApplicationContractMapper.ToDto)
                .ToList();

        public OperationResult AddInstallation(string folderPath) =>
            _services.Installations.AddInstallation(folderPath);

        public OperationResult RemoveInstallation(string installationId) =>
            _services.Installations.RemoveInstallation(installationId);

        public OperationResult SetActiveInstallation(string installationId) =>
            _services.Installations.SetActiveInstallation(installationId);

        public IReadOnlyList<StagingProfileDto> GetStagingProfiles(string? installationId = null) =>
            _services.Staging.GetProfiles(installationId)
                .Select(ApplicationContractMapper.ToDto)
                .ToList();

        public StagingEligibilityDto CanCreateStaging(string installationId) =>
            ApplicationContractMapper.ToDto(_services.Staging.CanCreate(installationId));

        public StagingProfileDto CreateStaging(string installationId, string? stagingRoot = null) =>
            ApplicationContractMapper.ToDto(_services.Staging.Create(installationId, stagingRoot));

        public StagingProfileDto RebuildStaging(string stagingId) =>
            ApplicationContractMapper.ToDto(_services.Staging.Rebuild(stagingId));

        public StagingValidationDto ValidateStaging(string stagingId, bool full = false) =>
            ApplicationContractMapper.ToDto(_services.Staging.Validate(stagingId, full));

        public StagingFolderDto ResolveStagingFolder(string stagingId)
        {
            string path;
            var result = _services.Staging.ResolveFolder(stagingId, out path);
            return ApplicationContractMapper.ToDto(result.Success, path, result.ErrorMessage ?? string.Empty);
        }

        public StagingValidationDto RefreshStaging(string stagingId) =>
            ApplicationContractMapper.ToDto(_services.Staging.Refresh(stagingId));

        public OperationResult RemoveStaging(string stagingId, bool confirmed, bool preserveSaves) =>
            _services.Staging.Remove(stagingId, confirmed, preserveSaves);

        private GameInstallationInfo? GetActiveInstallation() =>
            _services.Installations.GetActiveInstallation();

        private string? GetActiveInstallationPath() =>
            GetActiveInstallation()?.Installation.Path;

        public ManagerLogDirectoryDto GetManagerLogDirectory()
        {
            var gameFolder = GetActiveInstallationPath() ?? _services.Settings.Load().GameFolderPath?.Trim();
            if (string.IsNullOrWhiteSpace(gameFolder)
                || !Directory.Exists(gameFolder)
                || !_services.Installation.IsInstalled(gameFolder))
            {
                return new ManagerLogDirectoryDto();
            }

            return new ManagerLogDirectoryDto
            {
                GameFolderPath = gameFolder,
                LogsDirectory = AsherPaths.GetLogsFolderPath(gameFolder)
            };
        }

        public bool IsGameInstalled(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            return !string.IsNullOrWhiteSpace(path) && _services.Installation.IsInstalled(path);
        }

        public bool HasRestorableBackup(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            return !string.IsNullOrWhiteSpace(path)
                   && _services.Installation.HasRestorableBackup(path);
        }

        public string DescribeInstallState(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            return string.IsNullOrWhiteSpace(path)
                ? "Nenhum caminho de jogo configurado."
                : _services.Installation.DescribeInstallState(path);
        }

        public InstallStateDto GetInstallState(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(path))
                return ApplicationContractMapper.ToDto(new InstallStateInfo());

            return ApplicationContractMapper.ToDto(_services.Installation.GetInstallState(path));
        }

        public async Task<IReadOnlyList<ManagedModDto>> GetModsAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mods = await _services.Patches.GetModsAsync();
            return mods.Select(ApplicationContractMapper.ToDto).ToList();
        }

        public async Task<OperationResult> SetModEnabledAsync(
            string modFileName,
            bool enabled,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.Patches.SetModEnabledAsync(modFileName, enabled))
                return OperationResult.Succeeded();

            return OperationResult.Failed($"Failed to set mod '{modFileName}' enabled={enabled}.");
        }

        public async Task<IReadOnlyList<OptInModuleDto>> GetOptInModulesAsync(
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var modules = await _services.Patches.GetOptInModulesAsync();
            return modules.Select(ApplicationContractMapper.ToDto).ToList();
        }

        public async Task<ModuleInstallResultDto> InstallModuleAsync(
            string moduleId,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_services.OperationGate.TryEnter())
            {
                return new ModuleInstallResultDto
                {
                    Success = false,
                    Code = "busy",
                    ErrorMessage = "Another installation operation is already running."
                };
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var result = await _services.Patches.InstallOptInModuleAsync(moduleId);
                return ApplicationContractMapper.ToDto(result);
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        public async Task<IReadOnlyList<ContentReplacementDto>> GetContentReplacementsAsync(
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var replacements = await _services.ContentPatcher.GetReplacementsAsync();
            return replacements.Select(ToDto).ToList();
        }

        public async Task<OperationResult> AddContentReplacementAsync(
            string target,
            string sourceFilePath,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.ContentPatcher.AddReplacementAsync(target, sourceFilePath))
                return OperationResult.Succeeded();

            return OperationResult.Failed($"Failed to add content replacement for '{target}'.");
        }

        public async Task<OperationResult> UpdateContentReplacementAsync(
            string originalTarget,
            string target,
            string? sourceFilePath,
            bool enabled,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.ContentPatcher.UpdateReplacementAsync(
                    originalTarget,
                    target,
                    sourceFilePath,
                    enabled))
            {
                return OperationResult.Succeeded();
            }

            return OperationResult.Failed($"Failed to update content replacement for '{originalTarget}'.");
        }

        public async Task<OperationResult> RemoveContentReplacementAsync(
            string target,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.ContentPatcher.RemoveReplacementAsync(target))
                return OperationResult.Succeeded();

            return OperationResult.Failed($"Failed to remove content replacement for '{target}'.");
        }

        public async Task<OperationResult> SetContentReplacementEnabledAsync(
            string target,
            bool enabled,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (await _services.ContentPatcher.SetReplacementEnabledAsync(target, enabled))
                return OperationResult.Succeeded();

            return OperationResult.Failed($"Failed to set content replacement '{target}' enabled={enabled}.");
        }

        public Task<AudioManagerStateDto> GetAudioManagerStateAsync(
            CancellationToken cancellationToken = default) =>
            _services.Audio.GetStateAsync(cancellationToken);

        public Task<AudioManagerResultDto> ImportAudioReplacementAsync(
            string cue,
            string sourceFilePath,
            CancellationToken cancellationToken = default) =>
            _services.Audio.ImportAsync(cue, sourceFilePath, cancellationToken);

        public Task<AudioManagerResultDto> RemoveAudioReplacementAsync(
            string cue,
            CancellationToken cancellationToken = default) =>
            _services.Audio.RemoveAsync(cue, cancellationToken);

        public Task<AudioManagerResultDto> SetAudioReplacementGainAsync(
            string cue,
            double gainDb,
            CancellationToken cancellationToken = default) =>
            _services.Audio.SetGainAsync(cue, gainDb, cancellationToken);

        public Task<AudioFileInfoDto> InspectAudioFileAsync(
            string sourceFilePath,
            CancellationToken cancellationToken = default) =>
            _services.Audio.InspectAsync(sourceFilePath, cancellationToken);

        public async Task<InstallationResultDto> InstallAsync(
            GameFolderDto gameInfo,
            IProgress<InstallationProgressDto>? progress = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!_services.OperationGate.TryEnter())
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "Another installation operation is already running."
                };
            }

            try
            {
                var result = await _services.Installation.InstallAsync(
                    ApplicationContractMapper.ToCore(gameInfo),
                    CreateProgress(progress),
                    cancellationToken);

                return ApplicationContractMapper.ToDto(result);
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        public async Task<InstallationResultDto> UninstallAsync(
            string? gameFolderPath = null,
            IProgress<InstallationProgressDto>? progress = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var path = gameFolderPath ?? GetActiveInstallationPath() ?? ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "No game folder path is configured."
                };
            }

            if (!_services.OperationGate.TryEnter())
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "Another installation operation is already running."
                };
            }

            try
            {
                var result = await _services.Installation.UninstallAsync(
                    path,
                    CreateProgress(progress),
                    cancellationToken);
                if (result.Success)
                    _services.Installations.MarkUninstalled(path);

                return ApplicationContractMapper.ToDto(result);
            }
            finally
            {
                _services.OperationGate.Exit();
            }
        }

        public OperationResult LaunchGame()
        {
            if (_services.Launch.TryLaunchGame(out var errorMessage))
                return OperationResult.Succeeded();

            return OperationResult.Failed(errorMessage);
        }

        public void MarkInstalled(string gameFolderPath, string gameVersion)
        {
            InstallFlowTrace.Log("MarkInstalled", $"path={gameFolderPath} version={gameVersion}");
            _services.Installations.MarkInstalled(gameFolderPath, gameVersion);
        }

        public void MarkUninstalled(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? GetActiveInstallationPath() ?? string.Empty;
            InstallFlowTrace.Log("MarkUninstalled", $"path={path}");
            _services.Installations.MarkUninstalled(path);
        }

        private static IProgress<InstallationProgress> CreateProgress(IProgress<InstallationProgressDto>? progress)
        {
            if (progress == null)
                return NoProgress;

            return new Progress<InstallationProgress>(value =>
                progress.Report(ApplicationContractMapper.ToDto(value)));
        }

        private static ContentReplacementDto ToDto(ContentPatcher.ContentReplacement replacement) => new()
        {
            Target = replacement.Target,
            FromFile = replacement.FromFile,
            IsEnabled = replacement.IsEnabled
        };
    }
}






