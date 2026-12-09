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
            "Asher.SDK.dll",
            "0Harmony.dll"
        };

        public override IReadOnlyList<string> ManagedRuntimeFiles => RequiredRuntimeFiles;

        public override IReadOnlyList<string> DefaultModFiles { get; } = new[]
        {
            "Asher.Patching.DebugEnabler.dll",
            "Asher.Patching.IntroSkipper.dll",
            "Asher.Patching.GraphicsDeprofiler.dll",
            "Asher.Patching.MuteVoiceActing.dll",
            "Asher.Patching.OverheatDisabler.dll",
            "Asher.Patching.PrevStateFix.dll",
            "Asher.Patching.SwitchLang.dll",
            "Asher.Patching.FullscreenSwitch.dll",
            "Asher.Patching.SessionState.dll"
        };

        public override IReadOnlyList<string> DefaultDisabledModFiles { get; } = new[]
        {
            "Asher.Patching.DisableAirSeek.dll",
            "Asher.Patching.DisableDropDespawn.dll"
        };

        public override IReadOnlyList<string> DefaultModsSourceFolderNames { get; } = new[]
        {
            AsherPaths.DefaultModsFolderName
        };
    }
}
