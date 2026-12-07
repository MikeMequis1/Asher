namespace Asher.SDK.Patching.Core
{
    /// <summary>
    /// Base class for PreInit modules.
    /// The default name comes from the <c>[assembly: AsherMod]</c> metadata on the mod assembly.
    /// </summary>
    public abstract class BaseAsherPreInitModule : IAsherPreInitModule
    {
        /// <summary>
        /// Module name. Defaults to the <see cref="AsherModAttribute.DisplayName"/> of the concrete type's assembly.
        /// </summary>
        public virtual string Name => AsherModMetadata.GetDisplayName(GetType());

        /// <summary>
        /// Runs the pre-initialization logic before any patch is applied.
        /// </summary>
        public abstract void Execute();
    }
}
