using HarmonyLib;
using System;
using System.Collections.Generic;

namespace Asher.SDK.Patching.Core
{
    /// <summary>
    /// Base class for Harmony patch modules.
    /// The default name comes from the <c>[assembly: AsherMod]</c> metadata on the mod assembly.
    /// </summary>
    public abstract class BaseAsherPatchModule : IAsherPatchModule
    {
        /// <summary>
        /// Module name. Defaults to the <see cref="AsherModAttribute.DisplayName"/> of the concrete type's assembly.
        /// </summary>
        public virtual string Name => AsherModMetadata.GetDisplayName(GetType());

        /// <summary>
        /// Applies the patches using the Harmony instance supplied by the runtime.
        /// </summary>
        /// <param name="harmony">Harmony instance shared by the runtime.</param>
        public abstract void Apply(Harmony harmony);

        /// <summary>
        /// Returns the types that contain Harmony patches.
        /// The default implementation returns an empty collection.
        /// </summary>
        /// <returns>An empty collection.</returns>
        /// <remarks>The current runtime calls <see cref="Apply"/> and does not query this method.</remarks>
        public virtual IEnumerable<Type> GetPatchTypes() => Array.Empty<Type>();
    }
}
