using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;

namespace Asher.Services.Implementations
{
    public sealed class ModuleIdentitySpec
    {
        public string ModuleId { get; init; } = string.Empty;
        public string FileName { get; init; } = string.Empty;
        public string AssemblyName { get; init; } = string.Empty;
        public IReadOnlyList<string> AllowedVersions { get; init; } = Array.Empty<string>();
        public IReadOnlyList<string> RequiredReferences { get; init; } = Array.Empty<string>();
        public string Architecture { get; init; } = "x86";
        public string Policy { get; init; } = "default";
        public string? ExpectedSha256 { get; init; }
    }

    public sealed class ModuleValidationResult
    {
        public bool IsValid { get; init; }
        public string State { get; init; } = "invalid";
        public string? ReasonCode { get; init; }
        public string? Reason { get; init; }
        public string? AssemblyName { get; init; }
        public string? Version { get; init; }
        public string? Sha256 { get; init; }
    }

    public static class ModuleManifestCatalog
    {
        private const string DefaultVersion = "1.0.0.0";

        private static IReadOnlyList<string> DefaultReferences { get; } = new[] { "0Harmony", "Asher.SDK" };

        public static IReadOnlyList<ModuleIdentitySpec> KnownModules { get; } = CreateKnownModules();

        public static ModuleIdentitySpec? Find(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
                return null;

            return KnownModules.FirstOrDefault(spec =>
                string.Equals(spec.FileName, fileName, StringComparison.OrdinalIgnoreCase));
        }

        private static IReadOnlyList<ModuleIdentitySpec> CreateKnownModules()
        {
            ModuleIdentitySpec Spec(string moduleId, string fileName, string? version = null) => new()
            {
                ModuleId = moduleId,
                FileName = fileName,
                AssemblyName = Path.GetFileNameWithoutExtension(fileName),
                AllowedVersions = new[] { version ?? DefaultVersion },
                RequiredReferences = DefaultReferences,
                Architecture = "x86",
                Policy = "default"
            };

            return new[]
            {
                Spec("audio", "Asher.Patching.Audio.dll", "0.0.0.0"),
                Spec("content-patcher", "Asher.Patching.ContentPatcher.dll"),
                Spec("debug-enabler", "Asher.Patching.DebugEnabler.dll"),
                Spec("disable-air-seek", "Asher.Patching.DisableAirSeek.dll"),
                Spec("disable-drop-despawn", "Asher.Patching.DisableDropDespawn.dll"),
                Spec("fullscreen-switch", "Asher.Patching.FullscreenSwitch.dll"),
                Spec("graphics-deprofiler", "Asher.Patching.GraphicsDeprofiler.dll"),
                Spec("intro-skipper", "Asher.Patching.IntroSkipper.dll"),
                Spec("mute-voice-acting", "Asher.Patching.MuteVoiceActing.dll"),
                Spec("overheat-disabler", "Asher.Patching.OverheatDisabler.dll"),
                Spec("prev-state-fix", "Asher.Patching.PrevStateFix.dll"),
                Spec("rich-presence", "Asher.Patching.RichPresence.dll"),
                Spec("session-state", "Asher.Patching.SessionState.dll"),
                Spec("switch-lang", "Asher.Patching.SwitchLang.dll")
            };
        }
    }

    /// <summary>
    /// Validates a module DLL by reading PE/.NET metadata and hashing the file; never loads or executes
    /// the assembly. Known modules are checked against their identity manifest; unknown custom DLLs
    /// still must be valid managed IL assemblies.
    /// </summary>
    public static class ModuleIntegrityValidator
    {
        public static ModuleValidationResult Validate(string filePath, ModuleIdentitySpec? spec = null)
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
                return Invalid("missing", "file_missing", "Module file is missing.");

            var info = new FileInfo(filePath);
            var fileName = info.Name;
            if (spec == null)
                spec = ModuleManifestCatalog.Find(fileName);

            if (info.Length == 0)
                return Invalid("invalid", "empty_file", "Module file is empty.", sha256: ComputeSha256(filePath));

            if (info.Length < 64)
                return Invalid("invalid", "invalid_pe", "Module file is too small to be a PE assembly.", sha256: ComputeSha256(filePath));

            try
            {
                using var stream = File.OpenRead(filePath);
                using var pe = new PEReader(stream);
                if (!pe.HasMetadata)
                    return Invalid("invalid", "not_managed_pe", "Module is not a managed PE assembly.", sha256: ComputeSha256(filePath));

                var headers = pe.PEHeaders;
                var machine = headers.CoffHeader.Machine;
                var corFlags = headers.CorHeader?.Flags ?? 0;
                if (machine != Machine.I386 || (corFlags & CorFlags.ILOnly) == 0)
                {
                    return Invalid(
                        "invalid",
                        "architecture_unsupported",
                        $"Module PE architecture is not a supported x86/AnyCPU managed assembly (machine={machine}, flags={corFlags}).",
                        sha256: ComputeSha256(filePath));
                }

                if ((corFlags & CorFlags.Requires32Bit) == 0)
                {
                    return Invalid(
                        "invalid",
                        "architecture_unsupported",
                        "Module is not marked x86/32-bit required for the game runtime.",
                        sha256: ComputeSha256(filePath));
                }

                var metadata = pe.GetMetadataReader();
                var definition = metadata.GetAssemblyDefinition();
                var assemblyName = metadata.GetString(definition.Name);
                var version = definition.Version.ToString();
                var references = metadata.AssemblyReferences
                    .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                var hash = ComputeSha256(filePath);

                if (spec != null)
                {
                    if (!string.Equals(assemblyName, spec.AssemblyName, StringComparison.Ordinal))
                    {
                        return Invalid(
                            "invalid",
                            "assembly_name_mismatch",
                            $"Expected assembly '{spec.AssemblyName}', found '{assemblyName}'.",
                            assemblyName,
                            version,
                            hash);
                    }

                    if (spec.AllowedVersions.Count > 0 && !spec.AllowedVersions.Contains(version, StringComparer.Ordinal))
                    {
                        return Invalid(
                            "invalid",
                            "version_incompatible",
                            $"Assembly version '{version}' is not compatible (expected {string.Join("/", spec.AllowedVersions)}).",
                            assemblyName,
                            version,
                            hash);
                    }

                    foreach (var required in spec.RequiredReferences)
                    {
                        if (!references.Contains(required))
                        {
                            return Invalid(
                                "invalid",
                                "dependency_missing",
                                $"Required assembly reference '{required}' is missing.",
                                assemblyName,
                                version,
                                hash);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(spec.ExpectedSha256)
                        && !string.Equals(hash, spec.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        return Invalid(
                            "invalid",
                            "hash_mismatch",
                            "Module SHA-256 does not match the expected official artifact.",
                            assemblyName,
                            version,
                            hash);
                    }
                }
                else if (!string.Equals(assemblyName, Path.GetFileNameWithoutExtension(fileName), StringComparison.Ordinal))
                {
                    return Invalid(
                        "invalid",
                        "assembly_name_mismatch",
                        $"Custom module file name '{fileName}' does not match assembly name '{assemblyName}'.",
                        assemblyName,
                        version,
                        hash);
                }

                return new ModuleValidationResult
                {
                    IsValid = true,
                    State = "valid",
                    AssemblyName = assemblyName,
                    Version = version,
                    Sha256 = hash
                };
            }
            catch (BadImageFormatException)
            {
                return Invalid("invalid", "invalid_pe", "File is not a valid PE/.NET assembly.", sha256: ComputeSha256(filePath));
            }
            catch (Exception ex)
            {
                return Invalid("invalid", "metadata_unreadable", "Could not read module metadata: " + ex.Message, sha256: ComputeSha256(filePath));
            }
        }

        private static ModuleValidationResult Invalid(
            string state,
            string code,
            string reason,
            string? assemblyName = null,
            string? version = null,
            string? sha256 = null) => new()
        {
            IsValid = false,
            State = state,
            ReasonCode = code,
            Reason = reason,
            AssemblyName = assemblyName,
            Version = version,
            Sha256 = sha256
        };

        private static string ComputeSha256(string filePath)
        {
            try
            {
                using var stream = File.OpenRead(filePath);
                return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}
