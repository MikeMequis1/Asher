using Asher.ContentPatcher.EffectPoc;
using Microsoft.Xna.Framework.Graphics;
using System.Collections.Generic;

namespace Asher.Patching.ContentPatcher.EffectPoc
{
    internal sealed class XnaEffectMetadata : IEffectMetadata
    {
        private XnaEffectMetadata(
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

        public static XnaEffectMetadata From(Effect effect)
        {
            var names = new List<string>();
            foreach (var parameter in effect.Parameters)
                names.Add(parameter.Name);

            return new XnaEffectMetadata(
                names,
                effect.Techniques.Count,
                effect.CurrentTechnique?.Passes?.Count ?? 0);
        }
    }
}
