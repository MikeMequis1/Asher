using Asher.Core;
using Asher.Services.Interfaces;

namespace Asher.Services.Platform
{
    /// <summary>Windows runtime payload: managed runtime + Harmony + the default mods.</summary>
    public sealed class WindowsRuntimeDeployment : RuntimeDeploymentBase, IRuntimeDeployment
    {
        public override IReadOnlyList<string> RequiredRuntimeFiles { get; } = new[]
        {
            "Asher.Runtime.dll",
            "Asher.Runtime.Staging.dll",
            "Asher.SDK.dll",
            "0Harmony.dll",
            // MIT notice for 0Harmony and the MonoMod/Cecil code merged into it.
            "THIRD-PARTY-NOTICES.md"
        };

        public override IReadOnlyList<string> ManagedRuntimeFiles => RequiredRuntimeFiles;

        protected override IReadOnlyList<string> InstallationDetectionFiles { get; } = new[]
        {
            "Asher.Runtime.dll",
            "Asher.SDK.dll",
            "0Harmony.dll"
        };

        /// <summary>
        /// Patches enabled on a fresh installation. SessionState is a hidden dependency of
        /// Rich Presence; every other shipped module is staged under disabled/.
        /// </summary>
        public override IReadOnlyList<string> DefaultModFiles { get; } = new[]
        {
            "Asher.Patching.RichPresence.dll",
            "Asher.Patching.SwitchLang.dll",
            "Asher.Patching.FullscreenSwitch.dll",
            "Asher.Patching.SessionState.dll"
        };

        public override IReadOnlyList<string> DefaultModSupportFiles { get; } = new[]
        {
            "Asher.Patching.MusicReplacer/FAudio.dll",
            "Asher.Patching.MusicReplacer/LICENSE",
            "Asher.Patching.MusicReplacer/THIRD-PARTY-NOTICES.md"
        };

        protected override void BeforeDeployDefaultMods(string gameFolderPath)
        {
            MusicReplacerLegacyMigration.MigrateSupportFolder(gameFolderPath);
        }

        protected override void AfterDeployDefaultMods(string gameFolderPath)
        {
            MusicReplacerLegacyMigration.RetireLegacyModule(gameFolderPath);
        }

        public override IReadOnlyList<string> DefaultDisabledModFiles { get; } = new[]
        {
            "Asher.Patching.DebugEnabler.dll",
            "Asher.Patching.IntroSkipper.dll",
            "Asher.Patching.GraphicsDeprofiler.dll",
            "Asher.Patching.MuteVoiceActing.dll",
            "Asher.Patching.OverheatDisabler.dll",
            "Asher.Patching.PrevStateFix.dll",
            "Asher.Patching.ContentPatcher.dll",
            "Asher.Patching.MusicReplacer.dll",
            "Asher.Patching.DisableAirSeek.dll",
            "Asher.Patching.DisableDropDespawn.dll"
        };

        public override IReadOnlyList<string> DefaultModsSourceFolderNames { get; } = new[]
        {
            AsherPaths.DefaultModsFolderName
        };
    }
}
