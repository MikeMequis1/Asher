using Asher.Core;
using Asher.Core.Models;
using Asher.Services;
using Asher.Services.Application.Contracts;
using Asher.Services.Hosting;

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

        public void SaveSettings(ApplicationSettingsDto settings) =>
            _services.Settings.Save(ApplicationContractMapper.ToCore(settings));

        public ApplicationMode GetApplicationMode()
        {
            var settings = _services.Settings.Load();
            var candidate = settings.GameFolderPath;
            var installed = !string.IsNullOrWhiteSpace(candidate)
                            && _services.Installation.IsInstalled(candidate);
            return installed ? ApplicationMode.Manager : ApplicationMode.InstallWizard;
        }

        public PlatformInfoDto GetPlatformInfo() =>
            ApplicationContractMapper.ToDto(_services.Platform.Info);

        public GameFolderDto DetectGameFolder() =>
            ApplicationContractMapper.ToDto(_services.GameFolders.DetectGameFolder());

        public GameFolderDto GetGameFolderInfo(string folderPath) =>
            ApplicationContractMapper.ToDto(_services.GameFolders.GetInfo(folderPath));

        public string? ResolveGameFolderPath() => _services.Launch.ResolveGameFolderPath();

        public ManagerLogDirectoryDto GetManagerLogDirectory()
        {
            var gameFolder = _services.Settings.Load().GameFolderPath?.Trim();
            if (string.IsNullOrWhiteSpace(gameFolder) || !Directory.Exists(gameFolder))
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
            var path = gameFolderPath ?? ResolveGameFolderPath();
            return !string.IsNullOrWhiteSpace(path) && _services.Installation.IsInstalled(path);
        }

        public bool HasRestorableBackup(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? ResolveGameFolderPath();
            return !string.IsNullOrWhiteSpace(path)
                   && _services.Installation.HasRestorableBackup(path);
        }

        public string DescribeInstallState(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? ResolveGameFolderPath();
            return string.IsNullOrWhiteSpace(path)
                ? "Nenhum caminho de jogo configurado."
                : _services.Installation.DescribeInstallState(path);
        }

        public InstallStateDto GetInstallState(string? gameFolderPath = null)
        {
            var path = gameFolderPath ?? ResolveGameFolderPath();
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

        public async Task<InstallationResultDto> InstallAsync(
            GameFolderDto gameInfo,
            IProgress<InstallationProgressDto>? progress = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = await _services.Installation.InstallAsync(
                ApplicationContractMapper.ToCore(gameInfo),
                CreateProgress(progress));

            return ApplicationContractMapper.ToDto(result);
        }

        public async Task<InstallationResultDto> UninstallAsync(
            string? gameFolderPath = null,
            IProgress<InstallationProgressDto>? progress = null,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var path = gameFolderPath ?? ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(path))
            {
                return new InstallationResultDto
                {
                    Success = false,
                    Message = "No game folder path is configured."
                };
            }

            var result = await _services.Installation.UninstallAsync(path, CreateProgress(progress));
            return ApplicationContractMapper.ToDto(result);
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
            _services.Settings.MarkAsInstalled(gameFolderPath, gameVersion);
        }

        public void MarkUninstalled()
        {
            InstallFlowTrace.Log("MarkUninstalled", "settings flag cleared");
            _services.Settings.MarkAsUninstalled();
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
