using Asher.Core.Models;

namespace Asher.Services.Interfaces
{
    /// <summary>
    /// Serviço responsável pela instalação/preparação do jogo
    /// </summary>
    public interface IGameInstallationService
    {
        Task<InstallationResult> InstallAsync(GameFolderInfo gameInfo, IProgress<InstallationProgress> progress, CancellationToken cancellationToken = default);
        Task<InstallationResult> UninstallAsync(string gameFolderPath, IProgress<InstallationProgress> progress, CancellationToken cancellationToken = default);

        /// <summary>Complete uninstall: restores the game executable and removes the whole Asher folder.</summary>
        Task<InstallationResult> UninstallCompletelyAsync(
            string gameFolderPath,
            IProgress<InstallationProgress> progress,
            CancellationToken cancellationToken = default) =>
            UninstallAsync(gameFolderPath, progress, cancellationToken);

        bool IsInstalled(string gameFolderPath);
        bool HasRestorableBackup(string gameFolderPath);
        string DescribeInstallState(string gameFolderPath);
        InstallStateInfo GetInstallState(string gameFolderPath);
    }
}
