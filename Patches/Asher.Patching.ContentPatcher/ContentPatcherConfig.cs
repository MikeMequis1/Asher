using Asher.SDK.Patching.Core;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// Enables the patch via PreInit. BaseAsherPatchConfig flips the static
    /// <see cref="ContentPatcherPatch.Enabled"/> flag before Harmony modules load.
    /// </summary>
    public sealed class ContentPatcherConfig : BaseAsherPatchConfig<ContentPatcherPatch>
    {
    }
}
