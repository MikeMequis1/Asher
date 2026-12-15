using Asher.Core;
using Asher.Services.Application.Contracts;
using Asher.Services.Interfaces;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Asher.Services.Implementations
{
    /// <summary>
    /// File-based audio replacement management for the Audio Manager UI. It preserves the runtime
    /// schema, validates PCM16 WAV assets and writes audio.json atomically. Assets are copied under
    /// the module's Assets folder; removing an association never deletes a file.
    /// </summary>
    public sealed class AudioReplacementService : IAudioReplacementService
    {
        public const string ModuleFolderName = "Asher.Patching.Audio";
        public const string ConfigFileName = "audio.json";
        public const string AssetsFolderName = "Assets";
        public const string ModuleDllName = "Asher.Patching.Audio.dll";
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

        public AudioReplacementService(
            IGameLaunchService launch,
            Func<string, ModuleValidationResult>? validateModule = null)
        {
            _launch = launch;
            _validateModule = validateModule ?? (path =>
                ModuleIntegrityValidator.Validate(path, ModuleManifestCatalog.Find(Path.GetFileName(path))));
        }

        public Task<AudioManagerStateDto> GetStateAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(BuildState());
        }

        public Task<AudioManagerResultDto> ImportAsync(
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
                    return Task.FromResult(Fail(state, "The Asher.Patching.Audio module is not installed."));
                if (!state.NativePresent)
                    return Task.FromResult(Fail(state, "FAudio.dll is missing from the audio module folder."));
                if (!state.ConfigValid)
                    return Task.FromResult(Fail(state, state.ConfigError ?? "audio.json is invalid; fix it before editing."));
                if (string.IsNullOrWhiteSpace(cue) || !Catalog.Any(item => item.Cue == cue))
                    return Task.FromResult(Fail(state, "Unknown audio cue: " + cue));
                if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
                    return Task.FromResult(Fail(state, "The selected audio file does not exist."));

                var wav = ReadWav(sourceFilePath);
                if (!wav.Success)
                    return Task.FromResult(Fail(state, wav.Error ?? "Unsupported WAV file."));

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
                return Task.FromResult(new AudioManagerResultDto { Success = true, State = BuildState() });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new AudioManagerResultDto
                {
                    Success = false,
                    ErrorMessage = ex.Message,
                    State = BuildState()
                });
            }
        }

        public Task<AudioManagerResultDto> RemoveAsync(
            string cue,
            CancellationToken cancellationToken = default)
        {            try
            {
                var gameFolder = _launch.ResolveGameFolderPath();
                var state = BuildState();
                if (string.IsNullOrWhiteSpace(gameFolder))
                    return Task.FromResult(Fail(state, "No active Dust installation is available."));
                if (!state.ConfigValid)
                    return Task.FromResult(Fail(state, state.ConfigError ?? "audio.json is invalid; fix it before editing."));
                if (string.IsNullOrWhiteSpace(cue) || !Catalog.Any(item => item.Cue == cue))
                    return Task.FromResult(Fail(state, "Unknown audio cue: " + cue));

                string configPath = Path.Combine(GetModuleDirectory(gameFolder), ConfigFileName);
                if (!File.Exists(configPath))
                    return Task.FromResult(new AudioManagerResultDto { Success = true, State = state });

                JsonObject root = LoadConfigObject(configPath);
                JsonArray replacements = GetReplacements(root);
                for (int i = replacements.Count - 1; i >= 0; i--)
                {
                    if (replacements[i] is JsonObject item &&
                        string.Equals(GetString(item, "cue"), cue, StringComparison.Ordinal))
                        replacements.RemoveAt(i);
                }
                WriteConfigAtomic(configPath, root);
                return Task.FromResult(new AudioManagerResultDto { Success = true, State = BuildState() });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new AudioManagerResultDto
                {
                    Success = false,
                    ErrorMessage = ex.Message,
                    State = BuildState()
                });
            }
        }

        public Task<AudioManagerResultDto> SetGainAsync(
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
                    return Task.FromResult(Fail(state, state.ConfigError ?? "audio.json is invalid; fix it before editing."));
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
                return Task.FromResult(new AudioManagerResultDto { Success = true, State = BuildState() });
            }
            catch (Exception ex)
            {
                return Task.FromResult(new AudioManagerResultDto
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

        private AudioManagerStateDto BuildState()        {
            var state = new AudioManagerStateDto();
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
                            state.ConfigError = "audio.json contains a replacement without cue/asset.";
                            continue;
                        }
                        if (replacements.ContainsKey(cue))
                        {
                            state.ConfigValid = false;
                            state.ConfigError = "audio.json contains duplicate cue: " + cue;
                            continue;
                        }
                        double gainDb;
                        if (!TryReadGain(entry, out gainDb))
                        {
                            state.ConfigValid = false;
                            state.ConfigError = "audio.json contains an invalid gainDb for " + cue + ".";
                            continue;
                        }
                        replacements[cue] = (asset, enabled, gainDb);
                    }
                }
                catch (Exception ex)
                {
                    state.ConfigValid = false;
                    state.ConfigError = "audio.json is invalid: " + ex.Message;
                    replacements.Clear();
                }
            }

            var unknown = replacements.Keys
                .Where(cue => !Catalog.Any(item => item.Cue == cue))
                .OrderBy(cue => cue, StringComparer.Ordinal)
                .ToList();
            state.UnknownCues = unknown;
            state.UnknownCueCount = unknown.Count;

            var cues = new List<AudioCueDto>();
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
                            var wav = ReadWav(fullPath);
                            dto.Valid = wav.Success;
                            dto.Error = wav.Error;
                            dto.DurationSeconds = wav.DurationSeconds;
                            dto.SampleRate = wav.SampleRate;
                            dto.Channels = wav.Channels;
                            dto.Format = wav.Format;
                        }
                        else
                        {
                            dto.Error = "Asset file is missing.";
                        }
                    }
                    else
                    {
                        dto.Error = "Asset path escapes the module directory.";
                    }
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
                state.ConfigError = "audio.json is invalid.";
            return state;
        }

        private static AudioCueDto EmptyCue(string cue, int wave)
        {
            return new AudioCueDto { Cue = cue, Wave = wave, Valid = false };
        }

        private static AudioManagerResultDto Fail(AudioManagerStateDto state, string message)
        {
            return new AudioManagerResultDto { Success = false, ErrorMessage = message, State = state };
        }

        public Task<AudioFileInfoDto> InspectAsync(
            string sourceFilePath,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(sourceFilePath) || !File.Exists(sourceFilePath))
                return Task.FromResult(new AudioFileInfoDto { Success = false, ErrorMessage = "File not found." });
            var wav = ReadWav(sourceFilePath);
            return Task.FromResult(new AudioFileInfoDto
            {
                Success = wav.Success,
                ErrorMessage = wav.Error,
                FileName = Path.GetFileName(sourceFilePath),
                DurationSeconds = wav.DurationSeconds,
                SampleRate = wav.SampleRate,
                Channels = wav.Channels,
                Format = wav.Format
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
                ?? throw new InvalidDataException("audio.json root must be an object.");
            int version = node["version"]?.GetValue<int>() ?? 0;
            if (version != 1)
                throw new InvalidDataException("Unsupported audio.json version: " + version);
            if (node["replacements"] is not JsonArray)
                throw new InvalidDataException("audio.json replacements must be an array.");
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
            foreach (string existing in Directory.EnumerateFiles(assetsDirectory, "*.wav", SearchOption.TopDirectoryOnly))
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

        private sealed class WavValidation
        {
            public bool Success;
            public string? Error;
            public double? DurationSeconds;
            public int? SampleRate;
            public int? Channels;
            public string? Format;
        }

        private static WavValidation ReadWav(string path)
        {
            var result = new WavValidation();
            try
            {
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var reader = new BinaryReader(stream);
                if (stream.Length < 44)
                    return FailWav("WAV file is too small.");
                string riff = new string(reader.ReadChars(4));
                int riffSize = reader.ReadInt32();
                string wave = new string(reader.ReadChars(4));
                if (riff != "RIFF" || wave != "WAVE")
                    return FailWav("Not a RIFF/WAVE file.");

                int channels = 0, sampleRate = 0, blockAlign = 0, bits = 0;
                long dataOffset = -1, dataBytes = 0;
                while (stream.Position + 8 <= stream.Length)
                {
                    string id = new string(reader.ReadChars(4));
                    uint size = reader.ReadUInt32();
                    long body = stream.Position;
                    if (id == "fmt ")
                    {
                        if (size < 16 || body + size > stream.Length)
                            return FailWav("Invalid fmt chunk.");
                        ushort format = reader.ReadUInt16();
                        channels = reader.ReadUInt16();
                        sampleRate = reader.ReadInt32();
                        reader.ReadInt32();
                        blockAlign = reader.ReadUInt16();
                        bits = reader.ReadUInt16();
                        if (format != 1)
                            return FailWav("Only PCM WAV is supported.");
                        if (bits != 16)
                            return FailWav("Only PCM16 WAV is supported.");
                        if (channels != 1 && channels != 2)
                            return FailWav("Only mono/stereo WAV is supported.");
                        if (blockAlign != channels * 2)
                            return FailWav("Invalid WAV block alignment.");
                        if (sampleRate < 8000 || sampleRate > 192000)
                            return FailWav("Invalid WAV sample rate.");
                    }
                    else if (id == "data")
                    {
                        if (size == 0 || body + size > stream.Length)
                            return FailWav("Invalid data chunk.");
                        dataOffset = body;
                        dataBytes = size;
                        break;
                    }
                    stream.Position = body + size + (size & 1);
                }

                if (dataOffset < 0 || channels == 0)
                    return FailWav("WAV is missing fmt/data.");
                long frames = dataBytes / blockAlign;
                if (frames <= 0)
                    return FailWav("WAV has no complete frames.");
                result.Success = true;
                result.DurationSeconds = Math.Round((double)frames / sampleRate, 3);
                result.SampleRate = sampleRate;
                result.Channels = channels;
                result.Format = "PCM16 " + sampleRate + " Hz " + (channels == 1 ? "mono" : "stereo");
                return result;
            }
            catch (Exception ex)
            {
                return FailWav(ex.Message);
            }
        }

        private static WavValidation FailWav(string error)
        {
            return new WavValidation { Success = false, Error = error };
        }
    }
}
