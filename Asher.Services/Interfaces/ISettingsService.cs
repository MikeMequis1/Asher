using Asher.Core;

namespace Asher.Services.Interfaces
{
    public interface ISettingsService
    {
        AsherSettings Load();
        void Save(AsherSettings settings);

        /// <summary>Persists settings; the flag controls whether the active installation gameplay config is rewritten.</summary>
        void Save(AsherSettings settings, bool writeGameplayConfig);
        void MarkAsInstalled(string gameFolderPath, string gameVersion);
        void MarkAsUninstalled();
    }
}
