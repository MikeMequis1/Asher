using Asher.ContentPatcher.EffectPoc;
using Microsoft.Xna.Framework.Graphics;
using System.Collections.Generic;

namespace Asher.Patching.ContentPatcher.EffectPoc.Harness
{
    internal sealed class HarnessEffectMetadata : IEffectMetadata
    {
        private HarnessEffectMetadata(
            IReadOnlyCollection<string> parameterNames,
            int techniqueCount,
            int currentTechniquePassCount)
        {
            ParameterNames = parameterNames;
            TechniqueCount = techniqueCount;
            CurrentTechniquePassCount = currentTechniquePassCount;
        }

        public IReadOnlyCollection<string> ParameterNames { get; }
        public int TechniqueCount { get; }
        public int CurrentTechniquePassCount { get; }

        public static HarnessEffectMetadata From(Effect effect)
        {
            var names = new List<string>();
            foreach (var parameter in effect.Parameters)
                names.Add(parameter.Name);

            return new HarnessEffectMetadata(
                names,
                effect.Techniques.Count,
                effect.CurrentTechnique?.Passes?.Count ?? 0);
        }
    }
}
