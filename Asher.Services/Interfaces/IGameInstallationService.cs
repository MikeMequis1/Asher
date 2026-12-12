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
        bool IsInstalled(string gameFolderPath);
        bool HasRestorableBackup(string gameFolderPath);
        string DescribeInstallState(string gameFolderPath);
        InstallStateInfo GetInstallState(string gameFolderPath);
    }
}
