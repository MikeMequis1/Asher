using System.Collections.Generic;

namespace Asher.Core.Modules
{
    /// <summary>
    /// A module that ships in the manager payload but is not part of the default installed set.
    /// The id is the only value the UI may send; file names and paths are resolved server-side.
    /// </summary>
    public sealed class OptInModuleDefinition
    {
        public OptInModuleDefinition(string id, string fileName)
        {
            Id = id;
            FileName = fileName;
        }

        public string Id { get; }

        public string FileName { get; }
    }

    public static class OptInModuleCatalog
    {
        public static IReadOnlyList<OptInModuleDefinition> All { get; } = new[]
        {
            new OptInModuleDefinition("content-patcher", "Asher.Patching.ContentPatcher.dll"),
            new OptInModuleDefinition("rich-presence", "Asher.Patching.RichPresence.dll")
        };

        public static OptInModuleDefinition? Find(string? id)
        {
            if (string.IsNullOrWhiteSpace(id))
                return null;

            foreach (var module in All)
            {
                if (string.Equals(module.Id, id, System.StringComparison.Ordinal))
                    return module;
            }

            return null;
        }
    }
}
