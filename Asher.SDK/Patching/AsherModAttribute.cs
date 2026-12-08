using System;

namespace Asher.SDK.Patching
{
    /// <summary>
    /// Assembly-level mod metadata displayed by the Patch Manager.
    /// Apply it once per mod DLL: <c>[assembly: AsherMod("Name", "Description")]</c>.
    /// </summary>
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = false, Inherited = false)]
    public sealed class AsherModAttribute : Attribute
    {
        /// <summary>
        /// Creates the mod metadata.
        /// </summary>
        /// <param name="displayName">Name displayed in the Patch Manager; when null, it is stored as an empty string.</param>
        /// <param name="description">Short description displayed below the name; when null, it is stored as an empty string.</param>
        public AsherModAttribute(string displayName, string description = "")
        {
            DisplayName = displayName ?? string.Empty;
            Description = description ?? string.Empty;
        }

        /// <summary>
        /// Mod name displayed in the Patch Manager.
        /// </summary>
        public string DisplayName { get; }

        /// <summary>
        /// Short description displayed below the mod name.
        /// </summary>
        public string Description { get; }
    }
}
