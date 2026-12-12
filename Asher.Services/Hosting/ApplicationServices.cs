using Asher.Services.Implementations;
using Asher.Services.Installations;
using Asher.Services.Interfaces;
using Asher.Services.Platform;
using Asher.Services.Staging;

namespace Asher.Services.Hosting
{
    /// <summary>
    /// Single composition root for application services (no WPF/Prism).
    /// Platform-dependent operations are supplied by <see cref="PlatformServices.Create"/>.
    /// </summary>
    public sealed class ApplicationServices
    {
        public ISettingsService Settings { get; }
        public IGameInstallationService Installation { get; }
        public IGameFolderService GameFolders { get; }
        public IInstallationCatalogService Installations { get; }
        public OperationGate OperationGate { get; }
        public IGameLaunchService Launch { get; }
        public IPatchManagerService Patches { get; }
        public IContentPatcherService ContentPatcher { get; }
        public IAudioReplacementService Audio { get; }
        public IStagingService Staging { get; }
        public PlatformServices Platform { get; }

        private ApplicationServices(
            ISettingsService settings,
            IGameInstallationService installation,
            IGameFolderService gameFolders,
            IInstallationCatalogService installations,
            OperationGate operationGate,
            IGameLaunchService launch,
            IPatchManagerService patches,
            IContentPatcherService contentPatcher,
            IAudioReplacementService audio,
            IStagingService staging,
            PlatformServices platform)
        {
            Settings = settings;
            Installation = installation;
            GameFolders = gameFolders;
            Installations = installations;
            OperationGate = operationGate;
            Launch = launch;
            Patches = patches;
            ContentPatcher = contentPatcher;
            Audio = audio;
            Staging = staging;
            Platform = platform;
        }

        public static ApplicationServices Create()
        {
            var platform = PlatformServices.Create();

            var settings = new SettingsService();
            var installation = new GameInstallationService(
                platform.ExecutableLayout,
                platform.RuntimeDeployment,
                platform.Info);
            var gameFolders = new GameFolderService(platform.GameFolderDiscovery);
            var operationGate = new OperationGate();
            var installations = new InstallationCatalogService(
                settings,
                gameFolders,
                installation,
                platform.Info,
                operationGate);
            var launch = new GameLaunchService(
                installations,
                gameFolders,
                installation,
                platform.ProcessLauncher);
            var patches = new PatchManagerService(launch, platform.RuntimeDeployment);
            var contentPatcher = new ContentPatcherService(launch);
            var audio = new AudioReplacementService(launch);
            var staging = new StagingService(settings, platform.Info);

            return new ApplicationServices(
                settings,
                installation,
                gameFolders,
                installations,
                operationGate,
                launch,
                patches,
                contentPatcher,
                audio,
                staging,
                platform);
        }
    }
}

