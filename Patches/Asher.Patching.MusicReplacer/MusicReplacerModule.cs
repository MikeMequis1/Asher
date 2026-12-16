using System;
using System.Collections.Generic;
using System.IO;
using Asher.SDK;
using Asher.SDK.Patching;
using HarmonyLib;

namespace Asher.Patching.MusicReplacer
{
    public sealed class MusicReplacerModule : IAsherPatchModule
    {
        public string Name { get { return "MusicReplacer"; } }

        public IEnumerable<Type> GetPatchTypes() { return new Type[0]; }

        public void Apply(Harmony harmony)
        {
            string assemblyDirectory = null;
            try { assemblyDirectory = Path.GetDirectoryName(typeof(MusicReplacerModule).Assembly.Location); } catch { }
            string gameRoot = AsherEnvironment.GamePath.TrimEnd('\\', '/');
            string moduleDirectory = ResolveModuleDirectory(assemblyDirectory, gameRoot);
            HarmonyMusicHook.Apply(harmony, moduleDirectory);
        }

        /// <summary>
        /// The module DLL lives in the runtime's mods folder; its support folder is a sibling.
        /// Fallback to the default Asher layout when the assembly location is unavailable.
        /// </summary>
        public static string ResolveModuleDirectory(string assemblyDirectory, string gameRoot)
        {
            if (!string.IsNullOrEmpty(assemblyDirectory))
                return Path.Combine(assemblyDirectory, "Asher.Patching.MusicReplacer");
            return Path.Combine(gameRoot, "Asher", "Mods", "Asher.Patching.MusicReplacer");
        }
    }
}
