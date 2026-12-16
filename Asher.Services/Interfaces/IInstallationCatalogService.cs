using Asher.Core.Models;
using Asher.Services.Application;

namespace Asher.Services.Interfaces
{
    /// <summary>
    /// Registered game installations and the active selection. All mutations persist settings.
    /// </summary>
    public interface IInstallationCatalogService
    {
        bool IsBusy { get; }
        bool HasAnyInstalledInstallation();
        bool HasAnyUsableInstallation();

        IReadOnlyList<GameInstallationInfo> GetInstallations();
        IReadOnlyList<GameInstallationInfo> ScanInstallations();
        GameInstallationInfo? GetActiveInstallation();

        OperationResult AddInstallation(string folderPath);
        OperationResult RemoveInstallation(string installationId);

        /// <summary>
        /// Removes the registration (and target staging metadata) after a complete uninstall.
        /// The caller already holds the operation gate. When the catalog becomes empty this does
        /// not rewrite settings.json so the complete-uninstall cleanup can delete it.
        /// </summary>
        OperationResult RemoveInstallationForCleanup(string installationId, out bool catalogEmpty);

        OperationResult SetActiveInstallation(string installationId);
        OperationResult MarkInstalled(string folderPath, string gameVersion);
        OperationResult MarkUninstalled(string folderPath);
    }
}
