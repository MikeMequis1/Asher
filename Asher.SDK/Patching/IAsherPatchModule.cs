using HarmonyLib;
using System;
using System.Collections.Generic;

namespace Asher.SDK.Patching
{
    /// <summary>
    /// Contract for modules that apply Harmony patches to the game.
    /// The runtime creates implementations and calls <see cref="Apply"/> while loading mods.
    /// </summary>
    public interface IAsherPatchModule
    {
        /// <summary>
        /// Module name used in logs and messages.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Applies the patches using the Harmony instance supplied by the runtime.
        /// </summary>
        /// <param name="harmony">Harmony instance shared by the runtime.</param>
        /// <remarks>
        /// If the method throws, the runtime logs the error and does not count the module as applied.
        /// </remarks>
        void Apply(Harmony harmony);

        /// <summary>
        /// Returns the types that contain Harmony patches decorated with <c>[HarmonyPatch]</c>.
        /// Return <see cref="Array.Empty{T}"/> when patches are applied manually in <see cref="Apply"/>.
        /// </summary>
        /// <returns>The module's patch types.</returns>
        /// <remarks>The current loader calls <see cref="Apply"/> and does not query this method.</remarks>
        IEnumerable<Type> GetPatchTypes();
    }
}