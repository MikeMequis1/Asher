using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework.Graphics;

namespace Asher.Patching.ContentPatcher.V2
{
    internal sealed class XnaEffectMetadata : IEffectMetadata
    {
        private XnaEffectMetadata(
            IReadOnlyCollection<string> parameterNames,
            IReadOnlyList<string> techniqueNames,
            IReadOnlyList<int> techniquePassCounts,
            int currentTechniquePassCount)
        {
            ParameterNames = parameterNames;
            TechniqueNames = techniqueNames;
            TechniquePassCounts = techniquePassCounts;
            TechniqueCount = techniqueNames.Count;
            CurrentTechniquePassCount = currentTechniquePassCount;
        }

        public IReadOnlyCollection<string> ParameterNames { get; }
        public IReadOnlyList<string> TechniqueNames { get; }
        public IReadOnlyList<int> TechniquePassCounts { get; }
        public int TechniqueCount { get; }
        public int CurrentTechniquePassCount { get; }

        public static XnaEffectMetadata From(Effect effect)
        {
            var parameters = new List<string>();
            foreach (var parameter in effect.Parameters)
                parameters.Add(parameter.Name);

            var techniqueNames = new List<string>();
            var passCounts = new List<int>();
            foreach (var technique in effect.Techniques)
            {
                techniqueNames.Add(technique.Name);
                passCounts.Add(technique.Passes != null ? technique.Passes.Count : 0);
            }

            return new XnaEffectMetadata(
                parameters,
                techniqueNames,
                passCounts,
                effect.CurrentTechnique != null && effect.CurrentTechnique.Passes != null
                    ? effect.CurrentTechnique.Passes.Count
                    : 0);
        }
    }
}
