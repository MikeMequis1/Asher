using Asher.Core;
using Asher.Services.Interfaces;

namespace Asher.Services.Implementations
{
    public class GameLaunchService : IGameLaunchService
    {
        private readonly IInstallationCatalogService _catalog;
        private readonly IGameFolderService _gameFolderService;
        private readonly IGameInstallationService _installationService;
        private readonly IGameProcessLauncher _processLauncher;

        public GameLaunchService(
            IInstallationCatalogService catalog,
            IGameFolderService gameFolderService,
            IGameInstallationService installationService,
            IGameProcessLauncher processLauncher)
        {
            _catalog = catalog;
            _gameFolderService = gameFolderService;
            _installationService = installationService;
            _processLauncher = processLauncher;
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
            var gameFolder = ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder))
            {
                errorMessage = "Não foi possível localizar a pasta do jogo com o Asher instalado.";
                return false;
            }

            var executablePath = Path.Combine(gameFolder, AsherPaths.GameExecutableName);
            if (!File.Exists(executablePath))
            {
                errorMessage = $"Executável do jogo não encontrado: {executablePath}";
                return false;
            }

            // Refresh the mod configuration so direct launches (Steam/desktop) use the current
            // manager settings even if they were changed without pressing Save.
            GameplayConfigWriter.Write(gameFolder, AsherSettings.Load());

            return _processLauncher.TryStart(executablePath, gameFolder, out errorMessage);
        }
    }
}
