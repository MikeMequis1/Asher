using Asher.Core;
using Asher.Services.Interfaces;

namespace Asher.Services.Implementations
{
    public class SettingsService : ISettingsService
    {
        public AsherSettings Load() => AsherSettings.Load();

        public void Save(AsherSettings settings) => Save(settings, writeGameplayConfig: true);

        public void Save(AsherSettings settings, bool writeGameplayConfig)
        {
            settings.Save();

            if (writeGameplayConfig
                && !string.IsNullOrWhiteSpace(settings.GameFolderPath)
                && AsherPaths.IsAsherInstalledIn(settings.GameFolderPath))
            {
                GameplayConfigWriter.Write(settings.GameFolderPath, settings);
            }
        }

        public void MarkAsInstalled(string gameFolderPath, string gameVersion)
        {
            var settings = Load();
            settings.MarkAsInstalled(gameFolderPath, gameVersion);
        }

        public void MarkAsUninstalled()
        {
            var settings = Load();
            settings.MarkAsUninstalled();
        }
    }
}
