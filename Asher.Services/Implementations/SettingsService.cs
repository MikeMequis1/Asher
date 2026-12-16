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

            if (!writeGameplayConfig)
                return;

            // Global gameplay preferences are mirrored to every Asher-installed registration, not
            // only the active one, so switching installations cannot expose stale settings. Each
            // copy is written from the global settings; no installation's file feeds another.
            var written = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var installation in settings.Installations ?? new List<Asher.Core.Models.GameInstallation>())
            {
                if (string.IsNullOrWhiteSpace(installation.Path)
                    || !written.Add(installation.Path)
                    || !AsherPaths.IsAsherInstalledIn(installation.Path))
                {
                    continue;
                }
                GameplayConfigWriter.Write(installation.Path, settings);
            }

            if (!string.IsNullOrWhiteSpace(settings.GameFolderPath)
                && written.Add(settings.GameFolderPath)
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
