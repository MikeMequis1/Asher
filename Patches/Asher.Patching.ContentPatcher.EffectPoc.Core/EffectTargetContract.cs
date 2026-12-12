using System;
using System.Collections.Generic;

namespace Asher.ContentPatcher.EffectPoc
{
    /// <summary>
    /// Required Effect contract per Dust target. The game reads these parameters immediately after
    /// loading, so a replacement missing one can fail before any fallback can help.
    /// </summary>
    public sealed class EffectTargetContract
    {
        private static readonly Dictionary<string, EffectTargetContract> Contracts =
            new Dictionary<string, EffectTargetContract>(StringComparer.OrdinalIgnoreCase)
            {
                ["shaders/filter"] = new EffectTargetContract(
                    "shaders/filter",
                    new[] { "burn", "saturation", "r", "g", "b", "brite" }),
                ["shaders/refract"] = new EffectTargetContract(
                    "shaders/refract",
                    new[] { "strength" }),
                ["shaders/bloom"] = new EffectTargetContract(
                    "shaders/bloom",
                    new[] { "a", "v" }),
                ["shaders/mask"] = new EffectTargetContract(
                    "shaders/mask",
                    new[] { "MaskTexture" })
            };

        private EffectTargetContract(string target, IReadOnlyList<string> requiredParameters)
        {
            Target = target;
            RequiredParameters = requiredParameters;
        }

        public string Target { get; }
        public IReadOnlyList<string> RequiredParameters { get; }

        public static EffectTargetContract? For(string? target)
        {
            if (string.IsNullOrWhiteSpace(target))
                return null;

            return Contracts.TryGetValue(
                EffectReplacementPlanner.NormalizeTarget(target),
                out var contract)
                ? contract
                : null;
        }

        public static IReadOnlyCollection<string> KnownTargets => Contracts.Keys;
    }
}
