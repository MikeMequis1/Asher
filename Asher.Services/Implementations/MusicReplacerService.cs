using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Asher.Core;
using Asher.Services.Application.Contracts;
using Asher.Services.Interfaces;

namespace Asher.Services.Implementations
{
    /// <summary>
    /// File-based music replacement management for the MusicReplacer UI. It preserves the runtime
    /// schema, validates WAV/MP3/M4A/AAC assets and writes music-replacer.json atomically. Assets are copied under
    /// the module's Assets folder; removing an association never deletes a file.
    /// </summary>
    public sealed class MusicReplacerService : IMusicReplacerService
    {
        public const string ModuleFolderName = "Asher.Patching.MusicReplacer";
        public const string ConfigFileName = "music-replacer.json";
        public const string AssetsFolderName = "Assets";
        public const string ModuleDllName = "Asher.Patching.MusicReplacer.dll";
        public const string NativeDllName = "FAudio.dll";

        /// <summary>Per-cue gain limits in decibels. 0 dB is the default and keeps the old mix.</summary>
        public const double MinGainDb = -24;
        public const double MaxGainDb = 12;
        public const double GainStepDb = 0.5;

        private static readonly (string Cue, int Wave)[] Catalog =
        {
            ("forest", 0), ("glade", 1), ("boss1", 2), ("beauty", 3), ("cave", 4),
            ("snow", 5), ("villageforest", 6), ("challenge", 7), ("villagecave", 8),
            ("boss2", 9), ("boss3", 10), ("mansionchase", 11), ("grave", 12),
            ("lava", 13), ("villagelava", 14), ("souls", 15), ("gaius", 16),
            ("deathcrawl", 17), ("hyperdub", 18), ("worldmap", 19)
        };

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        private readonly IGameLaunchService _launch;
        private readonly Func<string, ModuleValidationResult> _validateModule;

        public MusicReplacerService(
            IGameLaunchService launch,
            Func<string, ModuleValidationResult>? validateModule = null)
        {
            _launch = launch;
            _validateModule = validateModule ?? (path =>
                ModuleIntegrityValidator.Validate(path, ModuleManifestCatalog.Find(Path.GetFileName(path))));
        }

        public Task<MusicReplacerStateDto> GetStateAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(BuildState());
        }

        public Task<MusicReplacerResultDto> ImportAsync(
            string cue,
            string sourceFilePath,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var gameFolder = _launch.ResolveGameFolderPath();
                var state = BuildState();
                if (string.IsNullOrWhiteSpace(gameFolder))
                    return Task.FromResult(Fail(state, "No active Dust installation is available."));
                if (!state.ModuleInstalled)
                    return Task.FromResult(Fail(state, "The Asher.Patching.MusicReplacer module is not installed."));
                if (!state.NativePresent)
                    return Task.FromResult(Fail(state, "FAudio.dll is missing from the MusicReplacer module folder."));
                if (!state.ConfigValid)
                    return Task.FromResult(Fail(state, state.ConfigError ?? "music-replacer.json is invalid; fix it before editing."));
                if (string.IsNullOrWhiteSpace(cue) || !Catalog.Any(item => item.Cue == cue))
                    return Task.FromResult(Fail(state, "Unknown audio cue: " + cue));
                if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
                    return Task.FromResult(Fail(state, "The selected audio file does not exist."));

                var info = MusicAssetInspector.Inspect(sourceFilePath);
                if (!info.Success)
                    return Task.FromResult(Fail(state, info.Error ?? "Unsupported audio file."));

                string moduleDirectory = GetModuleDirectory(gameFolder);
                string assetsDirectory = Path.Combine(moduleDirectory, AssetsFolderName);
                Directory.CreateDirectory(assetsDirectory);
                string assetRelative = ImportAsset(moduleDirectory, assetsDirectory, cue, sourceFilePath);
                string configPath = Path.Combine(moduleDirectory, ConfigFileName);
                JsonObject root = LoadConfigObject(configPath);
                JsonArray replacements = GetReplacements(root);
                JsonObject? existing = replacements
                    .OfType<JsonObject>()
                    .FirstOrDefault(item => string.Equals(GetString(item, "cue"), cue, StringComparison.Ordinal));
                if (existing == null)
                {
                    existing = new JsonObject();
                    existing["cue"] = cue;
                    replacements.Add(existing);
                }
                existing["asset"] = assetRelative.Replace('\\', '/');
                existing["enabled"] = true;
                WriteConfigAtomic(configPath, root);
                return Task.FromResult(new MusicReplacerResultDto { Success = true, State = BuildState() });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new MusicReplacerResultDto
                {
                    Success = false,
                    ErrorMessage = ex.Message,
                    State = BuildState()
                });
            }
        }

        public Task<MusicReplacerResultDto> RemoveAsync(
            string cue,
            CancellationToken cancellationToken = default)
        {            try
            {
                var gameFolder = _launch.ResolveGameFolderPath();
                var state = BuildState();
                if (string.IsNullOrWhiteSpace(gameFolder))
                    return Task.FromResult(Fail(state, "No active Dust installation is available."));
                if (!state.ConfigValid)
                    return Task.FromResult(Fail(state, state.ConfigError ?? "music-replacer.json is invalid; fix it before editing."));
                if (string.IsNullOrWhiteSpace(cue) || !Catalog.Any(item => item.Cue == cue))
                    return Task.FromResult(Fail(state, "Unknown audio cue: " + cue));

                string configPath = Path.Combine(GetModuleDirectory(gameFolder), ConfigFileName);
                if (!File.Exists(configPath))
                    return Task.FromResult(new MusicReplacerResultDto { Success = true, State = state });

                JsonObject root = LoadConfigObject(configPath);
                JsonArray replacements = GetReplacements(root);
                for (int i = replacements.Count - 1; i >= 0; i--)
                {
                    if (replacements[i] is JsonObject item &&
                        string.Equals(GetString(item, "cue"), cue, StringComparison.Ordinal))
                        replacements.RemoveAt(i);
                }
                WriteConfigAtomic(configPath, root);
                return Task.FromResult(new MusicReplacerResultDto { Success = true, State = BuildState() });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new MusicReplacerResultDto
                {
                    Success = false,
                    ErrorMessage = ex.Message,
                    State = BuildState()
                });
            }
        }

        public Task<MusicReplacerResultDto> SetGainAsync(
            string cue,
            double gainDb,
            CancellationToken cancellationToken = default)
        {
            try
            {
                var gameFolder = _launch.ResolveGameFolderPath();
                var state = BuildState();
                if (string.IsNullOrWhiteSpace(gameFolder))
                    return Task.FromResult(Fail(state, "No active Dust installation is available."));
                if (!state.ConfigValid)
                    return Task.FromResult(Fail(state, state.ConfigError ?? "music-replacer.json is invalid; fix it before editing."));
                if (string.IsNullOrWhiteSpace(cue) || !Catalog.Any(item => item.Cue == cue))
                    return Task.FromResult(Fail(state, "Unknown audio cue: " + cue));
                if (!IsValidGain(gainDb))
                    return Task.FromResult(Fail(state,
                        "Gain must be a finite number between " + MinGainDb + " and " + MaxGainDb + " dB."));

                string configPath = Path.Combine(GetModuleDirectory(gameFolder), ConfigFileName);
                if (!File.Exists(configPath))
                    return Task.FromResult(Fail(state, "No replacement is configured for " + cue + "."));

                JsonObject root = LoadConfigObject(configPath);
                JsonArray replacements = GetReplacements(root);
                JsonObject? existing = replacements
                    .OfType<JsonObject>()
                    .FirstOrDefault(item => string.Equals(GetString(item, "cue"), cue, StringComparison.Ordinal));
                if (existing == null)
                    return Task.FromResult(Fail(state, "No replacement is configured for " + cue + "."));

                existing["gainDb"] = Math.Round(gainDb / GainStepDb, MidpointRounding.AwayFromZero) * GainStepDb;
                WriteConfigAtomic(configPath, root);
                return Task.FromResult(new MusicReplacerResultDto { Success = true, State = BuildState() });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new MusicReplacerResultDto
                {
                    Success = false,
                    ErrorMessage = ex.Message,
                    State = BuildState()
                });
            }
        }

        private static bool IsValidGain(double gainDb)
        {
            return !double.IsNaN(gainDb) && !double.IsInfinity(gainDb)
                && gainDb >= MinGainDb && gainDb <= MaxGainDb;
        }

        private MusicReplacerStateDto BuildState()        {
            var state = new MusicReplacerStateDto();
            string? gameFolder = _launch.ResolveGameFolderPath();
            if (string.IsNullOrWhiteSpace(gameFolder))
            {
                state.ConfigValid = false;
                state.ConfigError = "No active Dust installation is available.";
                state.ConfigurationState = "no_installation";
                state.Cues = Catalog.Select(item => EmptyCue(item.Cue, item.Wave)).ToList();
                return state;
            }

            state.GameFolderPath = gameFolder;
            string moduleDirectory = GetModuleDirectory(gameFolder);
            state.ModuleDirectory = moduleDirectory;
            state.ConfigPath = Path.Combine(moduleDirectory, ConfigFileName);
            state.AssetsDirectory = Path.Combine(moduleDirectory, AssetsFolderName);
            var modulePath = Path.Combine(AsherPaths.GetModsFolderPath(gameFolder), ModuleDllName);
            var moduleExists = File.Exists(modulePath);
            var validation = _validateModule(modulePath);
            state.ModuleInstalled = moduleExists && validation.IsValid;
            state.ModuleState = !moduleExists ? "missing" : validation.IsValid ? "enabled" : "invalid";
            state.NativePresent = File.Exists(Path.Combine(moduleDirectory, NativeDllName));
            state.ConfigExists = File.Exists(state.ConfigPath);
            state.ConfigValid = true;

            var replacements = new Dictionary<string, (string Asset, bool Enabled, double GainDb)>(StringComparer.Ordinal);
            if (state.ConfigExists)
            {
                try
                {
                    JsonObject root = LoadConfigObject(state.ConfigPath);
                    JsonArray array = GetReplacements(root);
                    foreach (var entry in array.OfType<JsonObject>())
                    {
                        string? cue = GetString(entry, "cue");
                        string? asset = GetString(entry, "asset");
                        bool enabled = entry["enabled"] is null || entry["enabled"]!.GetValue<bool>();
                        if (string.IsNullOrWhiteSpace(cue) || string.IsNullOrWhiteSpace(asset))
                        {
                            state.ConfigValid = false;
                            state.ConfigError = "music-replacer.json contains a replacement without cue/asset.";
                            continue;
                        }
                        if (replacements.ContainsKey(cue))
                        {
                            state.ConfigValid = false;
                            state.ConfigError = "music-replacer.json contains duplicate cue: " + cue;
                            continue;
                        }
                        double gainDb;
                        if (!TryReadGain(entry, out gainDb))
                        {
                            state.ConfigValid = false;
                            state.ConfigError = "music-replacer.json contains an invalid gainDb for " + cue + ".";
                            continue;
                        }
                        replacements[cue] = (asset, enabled, gainDb);
                    }
                }
                catch (Exception ex)
                {
                    state.ConfigValid = false;
                    state.ConfigError = "music-replacer.json is invalid: " + ex.Message;
                    replacements.Clear();
                }
            }

            var unknown = replacements.Keys
                .Where(cue => !Catalog.Any(item => item.Cue == cue))
                .OrderBy(cue => cue, StringComparer.Ordinal)
                .ToList();
            state.UnknownCues = unknown;
            state.UnknownCueCount = unknown.Count;

            var cues = new List<MusicReplacerCueDto>();
            foreach (var item in Catalog)
            {
                var dto = EmptyCue(item.Cue, item.Wave);
                if (replacements.TryGetValue(item.Cue, out var replacement))
                {
                    dto.Configured = true;
                    dto.Enabled = replacement.Enabled;
                    dto.GainDb = replacement.GainDb;
                    dto.Asset = replacement.Asset;
                    dto.FileName = Path.GetFileName(replacement.Asset);
                    if (TryResolveAsset(moduleDirectory, replacement.Asset, out string fullPath))
                    {
                        dto.AssetExists = File.Exists(fullPath);
                        if (dto.AssetExists)
                        {
                            var info = MusicAssetInspector.Inspect(fullPath);
                            dto.Valid = info.Success;
                            dto.Error = info.Error;
                            dto.DurationSeconds = info.DurationSeconds;
                            dto.SampleRate = info.SampleRate;
                            dto.Channels = info.Channels;
                            dto.Format = info.Format;
                        }
                        else
                            dto.Error = "Asset file is missing.";
                    }
                    else
                        dto.Error = "Asset path escapes the module directory.";
                    dto.SharedBy = Catalog
                        .Where(other => other.Cue != item.Cue &&
                                        replacements.TryGetValue(other.Cue, out var shared) &&
                                        string.Equals(shared.Asset, replacement.Asset, StringComparison.OrdinalIgnoreCase))
                        .Select(other => other.Cue)
                        .ToList();
                }
                cues.Add(dto);
            }

            state.Cues = cues;
            state.ConfiguredCount = cues.Count(cue => cue.Configured);
            state.ValidCount = cues.Count(cue => cue.Configured && cue.Valid && cue.Enabled);
            state.ProblemCount = cues.Count(cue => cue.Configured && (!cue.Valid || !cue.Enabled)) + state.UnknownCueCount;
            state.ConfigurationState = !moduleExists
                ? "module_missing"
                : !state.ModuleInstalled
                    ? "module_invalid"
                    : !state.NativePresent
                    ? "native_missing"
                    : !state.ConfigExists
                        ? "no_config"
                        : !state.ConfigValid
                            ? "invalid"
                            : "valid";
            if (!state.ConfigValid && state.ConfigError == null)
                state.ConfigError = "music-replacer.json is invalid.";
            return state;
        }

        private static MusicReplacerCueDto EmptyCue(string cue, int wave)
        {
            return new MusicReplacerCueDto { Cue = cue, Wave = wave, Valid = false };
        }

        private static MusicReplacerResultDto Fail(MusicReplacerStateDto state, string message)
        {
            return new MusicReplacerResultDto { Success = false, ErrorMessage = message, State = state };
        }

        public Task<MusicReplacerFileInfoDto> InspectAsync(
            string sourceFilePath,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
                return Task.FromResult(new MusicReplacerFileInfoDto { Success = false, ErrorMessage = "File not found." });
            var info = MusicAssetInspector.Inspect(sourceFilePath);
            return Task.FromResult(new MusicReplacerFileInfoDto
            {
                Success = info.Success,
                ErrorMessage = info.Error,
                FileName = Path.GetFileName(sourceFilePath),
                DurationSeconds = info.DurationSeconds,
                SampleRate = info.SampleRate,
                Channels = info.Channels,
                Format = info.Format
            });
        }

        private static string GetModuleDirectory(string gameFolder)
        {
            return Path.Combine(AsherPaths.GetModsFolderPath(gameFolder), ModuleFolderName);
        }

        private static bool TryResolveAsset(string moduleDirectory, string relative, out string fullPath)
        {
            fullPath = string.Empty;
            if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative))
                return false;
            string root = Path.GetFullPath(moduleDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            string candidate = Path.GetFullPath(Path.Combine(moduleDirectory, relative));
            if (!candidate.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                return false;
            fullPath = candidate;
            return true;
        }

        private static JsonObject LoadConfigObject(string path)
        {
            if (!File.Exists(path))
            {
                var empty = new JsonObject { ["version"] = 1, ["replacements"] = new JsonArray() };
                return empty;
            }
            string json = File.ReadAllText(path);
            var node = JsonNode.Parse(json) as JsonObject
                ?? throw new InvalidDataException("music-replacer.json root must be an object.");
            int version = node["version"]?.GetValue<int>() ?? 0;
            if (version != 1)
                throw new InvalidDataException("Unsupported music-replacer.json version: " + version);
            if (node["replacements"] is not JsonArray)
                throw new InvalidDataException("music-replacer.json replacements must be an array.");
            return node;
        }

        private static JsonArray GetReplacements(JsonObject root)
        {
            if (root["replacements"] is JsonArray array)
                return array;
            array = new JsonArray();
            root["replacements"] = array;
            return array;
        }

        private static string? GetString(JsonObject item, string name)
        {
            try { return item[name]?.GetValue<string>(); }
            catch { return null; }
        }

        private static bool TryReadGain(JsonObject item, out double gainDb)
        {
            gainDb = 0;
            JsonNode? node = item["gainDb"];
            if (node is null) return true;
            try
            {
                gainDb = node.GetValue<double>();
            }
            catch
            {
                return false;
            }
            return IsValidGain(gainDb);
        }

        private static void WriteConfigAtomic(string path, JsonObject root)
        {
            string directory = Path.GetDirectoryName(path) ?? throw new InvalidOperationException("Invalid config path.");
            Directory.CreateDirectory(directory);
            string temp = Path.Combine(directory, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            string json = root.ToJsonString(JsonOptions);
            try
            {
                File.WriteAllText(temp, json);
                if (File.Exists(path))
                    File.Replace(temp, path, null);
                else
                    File.Move(temp, path);
            }
            catch
            {
                try { if (File.Exists(temp)) File.Delete(temp); } catch { }
                throw;
            }
        }

        private static string ImportAsset(string moduleDirectory, string assetsDirectory, string cue, string sourceFilePath)
        {
            string sourceFull = Path.GetFullPath(sourceFilePath);
            string assetsFull = Path.GetFullPath(assetsDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;
            if (sourceFull.StartsWith(assetsFull, StringComparison.OrdinalIgnoreCase))
                return Path.GetRelativePath(moduleDirectory, sourceFull);

            string sourceHash = HashFile(sourceFull);
            foreach (string existing in Directory.EnumerateFiles(assetsDirectory, "*", SearchOption.TopDirectoryOnly))
            {
                if (string.Equals(HashFile(existing), sourceHash, StringComparison.OrdinalIgnoreCase))
                    return Path.GetRelativePath(moduleDirectory, existing);
            }

            string baseName = SanitizeFileName(Path.GetFileNameWithoutExtension(sourceFilePath));
            if (string.IsNullOrWhiteSpace(baseName)) baseName = cue;
            string extension = Path.GetExtension(sourceFilePath).ToLowerInvariant();
            string targetName = baseName + extension;
            string target = Path.Combine(assetsDirectory, targetName);
            int index = 1;
            while (File.Exists(target) && !string.Equals(HashFile(target), sourceHash, StringComparison.OrdinalIgnoreCase))
            {
                targetName = baseName + "-" + index.ToString(System.Globalization.CultureInfo.InvariantCulture) + extension;
                target = Path.Combine(assetsDirectory, targetName);
                index++;
            }
            if (!File.Exists(target))
                File.Copy(sourceFull, target, overwrite: false);
            return Path.GetRelativePath(moduleDirectory, target);
        }

        private static string HashFile(string path)
        {
            using var stream = File.OpenRead(path);
            using var sha = SHA256.Create();
            return Convert.ToHexString(sha.ComputeHash(stream));
        }

        private static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = name.Select(c => invalid.Contains(c) ? '_' : c).ToArray();
            return new string(chars).Trim();
        }
    }
}
