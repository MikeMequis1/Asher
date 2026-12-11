using System;
using System.Collections.Generic;

namespace Asher.ContentPatcher.EffectPoc
{
    public interface IEffectMetadata
    {
        IReadOnlyCollection<string> ParameterNames { get; }
        int TechniqueCount { get; }
        int CurrentTechniquePassCount { get; }
    }

    public sealed class EffectValidationResult
    {
        private EffectValidationResult(bool isValid, string? error)
        {
            IsValid = isValid;
            Error = error;
        }

        public bool IsValid { get; }
        public string? Error { get; }

        public static EffectValidationResult Valid() => new EffectValidationResult(true, null);
        public static EffectValidationResult Invalid(string error) => new EffectValidationResult(false, error);
    }

    public static class EffectContractValidator
    {
        public static EffectValidationResult Validate(
            EffectTargetContract? contract,
            IEffectMetadata? metadata)
        {
            if (contract == null)
                return EffectValidationResult.Invalid("effect contract is required");

            if (metadata == null)
                return EffectValidationResult.Invalid("effect metadata is required");

            if (metadata.TechniqueCount <= 0)
                return EffectValidationResult.Invalid("effect has no techniques");

            if (metadata.CurrentTechniquePassCount <= 0)
                return EffectValidationResult.Invalid("effect has no passes");

            var names = new HashSet<string>(
                metadata.ParameterNames ?? Array.Empty<string>(),
                StringComparer.Ordinal);

            foreach (var parameter in contract.RequiredParameters)
            {
                if (!names.Contains(parameter))
                    return EffectValidationResult.Invalid("missing parameter '" + parameter + "'");
            }

            return EffectValidationResult.Valid();
        }
    }
}
