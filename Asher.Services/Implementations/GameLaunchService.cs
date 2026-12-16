using Asher.Core;
using Asher.Runtime.Staging;
using Asher.Services.Interfaces;
using Asher.Services.Staging;

namespace Asher.Services.Implementations
{
    public class GameLaunchService : IGameLaunchService
    {
        private readonly IInstallationCatalogService _catalog;
        private readonly IGameFolderService _gameFolderService;
        private readonly IGameInstallationService _installationService;
        private readonly IGameProcessLauncher _processLauncher;
        private readonly IStagingService? _staging;

        public GameLaunchService(
            IInstallationCatalogService catalog,
            IGameFolderService gameFolderService,
            IGameInstallationService installationService,
            IGameProcessLauncher processLauncher,
            IStagingService? staging = null)
        {
            _catalog = catalog;
            _gameFolderService = gameFolderService;
            _installationService = installationService;
            _processLauncher = processLauncher;
            _staging = staging;
        }

        public string? ResolveGameFolderPath()
        {
            var active = _catalog.GetActiveInstallation();
            if (active != null)
            {
                var activePath = active.Installation.Path;
                if (string.IsNullOrWhiteSpace(activePath) || !_installationService.IsInstalled(activePath))
                    return null;

                AsherPaths.MigrateLegacyLayout(activePath);
                return activePath;
            }

            // No catalog entry (e.g. an older settings file that has not been saved yet):
            // preserve the legacy single-installation resolution.
            var settings = AsherSettings.Load();
            if (!string.IsNullOrWhiteSpace(settings.GameFolderPath)
                && _installationService.IsInstalled(settings.GameFolderPath))
            {
                AsherPaths.MigrateLegacyLayout(settings.GameFolderPath);
                return settings.GameFolderPath;
            }

            var detected = _gameFolderService.DetectGameFolder();
            if (detected.IsValid && _installationService.IsInstalled(detected.Path))
                return detected.Path;

            return null;
        }

        public bool TryLaunchGame(out string? errorMessage)
        {
            var result = LaunchGame();
            errorMessage = result.ErrorMessage;
            return result.Success;
        }

        public Asher.Services.Application.OperationResult LaunchGame()
        {
            var launchFolder = ResolveGameFolderPath() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(launchFolder))
                return Asher.Services.Application.OperationResult.Failed(
                    "Não foi possível localizar a pasta do jogo com o Asher instalado.",
                    "game_not_configured");

            return LaunchInFolder(launchFolder, null);
        }

        public Asher.Services.Application.OperationResult LaunchStaging(string stagingId)
        {
            if (_staging == null)
                return Asher.Services.Application.OperationResult.Failed(
                    "Staging launch is not supported.",
                    "staging_launch_unavailable");

            var resolved = _staging.ResolveLaunch(
                stagingId,
                out var stagingWorkingCopy,
                out var stagingSaves);
            if (!resolved.Success)
            {
                return Asher.Services.Application.OperationResult.Failed(
                    resolved.ErrorMessage,
                    "staging_launch_unavailable",
                    new Dictionary<string, string> { ["stagingId"] = stagingId });
            }

            return LaunchInFolder(stagingWorkingCopy, stagingSaves);
        }

        private Asher.Services.Application.OperationResult LaunchInFolder(
            string launchFolder,
            string? stagingSavesRoot)
        {
            var executablePath = Path.Combine(launchFolder, AsherPaths.GameExecutableName);
            if (!File.Exists(executablePath))
            {
                return Asher.Services.Application.OperationResult.Failed(
                    $"Executável do jogo não encontrado: {executablePath}",
                    "game_executable_missing",
                    new Dictionary<string, string> { ["path"] = executablePath });
            }

            // Refresh the mod configuration so direct launches (Steam/desktop) use the current
            // manager settings even if they were changed without pressing Save.
            GameplayConfigWriter.Write(launchFolder, AsherSettings.Load());

            var environment = stagingSavesRoot == null
                ? null
                : new Dictionary<string, string>
                {
                    [StagingLaunchEnvironment.SavesRootVariable] = stagingSavesRoot
                };

            if (_processLauncher.TryStartDetailed(executablePath, launchFolder, environment, out var error))
                return Asher.Services.Application.OperationResult.Succeeded();

            return Asher.Services.Application.OperationResult.Failed(
                error?.Message,
                string.IsNullOrWhiteSpace(error?.Code) ? "launch_failed" : error!.Code,
                error?.Params);
        }
    }
}
