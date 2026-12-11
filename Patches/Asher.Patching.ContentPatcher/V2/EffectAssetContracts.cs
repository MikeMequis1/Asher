using System;
using System.Collections.Generic;

namespace Asher.Patching.ContentPatcher.V2
{
    public interface IEffectMetadata
    {
        IReadOnlyCollection<string> ParameterNames { get; }
        IReadOnlyList<string> TechniqueNames { get; }
        IReadOnlyList<int> TechniquePassCounts { get; }
        int TechniqueCount { get; }
        int CurrentTechniquePassCount { get; }
    }

    /// <summary>Compiled Effect plus its parameter metadata, as returned by the XNA factory.</summary>
    public interface IEffectAssetHandle : IDisposable
    {
        object Value { get; }
        IEffectMetadata Metadata { get; }
    }

    /// <summary>
    /// Creates the Effect from compiled FXO bytes. Production resolves GraphicsDevice through the
    /// content manager's IGraphicsDeviceService; tests return a handle without XNA.
    /// </summary>
    public interface IEffectAssetFactory
    {
        IEffectAssetHandle Create(object contentManager, byte[] bytes);
    }

    public sealed class EffectValidationResult
    {
        private EffectValidationResult(bool isValid, string error)
        {
            IsValid = isValid;
            Error = error;
        }

        public bool IsValid { get; }
        public string Error { get; }

        public static EffectValidationResult Valid() => new EffectValidationResult(true, string.Empty);
        public static EffectValidationResult Invalid(string error) => new EffectValidationResult(false, error);
    }

    /// <summary>
    /// Required parameter set per Dust target, copied from the validated Effect PoC. The game reads
    /// these parameters immediately after loading, so a replacement missing one must fall back.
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

        public static EffectTargetContract For(string target)
        {
            if (string.IsNullOrWhiteSpace(target))
                return null;

            EffectTargetContract contract;
            return Contracts.TryGetValue(AssetPathPolicy.NormalizeTarget(target), out contract)
                ? contract
                : null;
        }

        public static IReadOnlyCollection<string> KnownTargets => Contracts.Keys;
    }

    public static class EffectContractValidator
    {
        public static EffectValidationResult Validate(
            EffectTargetContract contract,
            IEffectMetadata metadata)
        {
            if (contract == null)
                return EffectValidationResult.Invalid("effect contract is required");

            if (metadata == null)
                return EffectValidationResult.Invalid("effect metadata is required");

            if (metadata.TechniqueCount <= 0)
                return EffectValidationResult.Invalid("effect has no techniques");

            if (metadata.CurrentTechniquePassCount <= 0)
                return EffectValidationResult.Invalid("effect has no passes");

            if (metadata.TechniquePassCounts != null)
            {
                for (var i = 0; i < metadata.TechniquePassCounts.Count; i++)
                {
                    if (metadata.TechniquePassCounts[i] <= 0)
                    {
                        return EffectValidationResult.Invalid(
                            "technique '" + TechniqueNameAt(metadata, i) + "' has no passes");
                    }
                }
            }

            var names = new HashSet<string>(
                metadata.ParameterNames ?? new string[0],
                StringComparer.Ordinal);

            foreach (var parameter in contract.RequiredParameters)
            {
                if (!names.Contains(parameter))
                    return EffectValidationResult.Invalid("missing parameter '" + parameter + "'");
            }

            return EffectValidationResult.Valid();
        }

        private static string TechniqueNameAt(IEffectMetadata metadata, int index)
        {
            if (metadata.TechniqueNames == null || index >= metadata.TechniqueNames.Count)
                return "#" + index;

            return metadata.TechniqueNames[index];
        }
    }
}
