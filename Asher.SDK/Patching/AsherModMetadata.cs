using System;
using System.Reflection;

namespace Asher.SDK.Patching
{
    /// <summary>
    /// Reads display metadata declared with <see cref="AsherModAttribute"/> on an assembly.
    /// </summary>
    public static class AsherModMetadata
    {
        /// <summary>
        /// Gets the display name for the assembly that contains <paramref name="type"/>.
        /// </summary>
        /// <param name="type">Type whose assembly is inspected.</param>
        /// <returns>The resolved display name for the type's assembly.</returns>
        public static string GetDisplayName(Type type) => GetDisplayName(type.Assembly);

        /// <summary>
        /// Gets the display name for the specified assembly.
        /// </summary>
        /// <param name="assembly">Assembly to inspect.</param>
        /// <returns>
        /// <see cref="AsherModAttribute.DisplayName"/> when set; otherwise,
        /// <see cref="AssemblyTitleAttribute.Title"/> when set; otherwise,
        /// the assembly's simple name; and <c>"Unknown mod"</c> when the assembly has no name.
        /// </returns>
        public static string GetDisplayName(Assembly assembly)
        {
            var mod = assembly.GetCustomAttribute<AsherModAttribute>();
            if (mod != null && !string.IsNullOrWhiteSpace(mod.DisplayName))
                return mod.DisplayName;

            var title = assembly.GetCustomAttribute<AssemblyTitleAttribute>();
            if (title != null && !string.IsNullOrWhiteSpace(title.Title))
                return title.Title;

            return assembly.GetName().Name ?? "Unknown mod";
        }
    }
}
