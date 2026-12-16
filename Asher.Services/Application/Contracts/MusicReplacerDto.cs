namespace Asher.Services.Application.Contracts
{
    public sealed class MusicReplacerCueDto
    {
        public string Cue { get; set; } = string.Empty;
        public int Wave { get; set; }
        public bool Configured { get; set; }
        public bool Enabled { get; set; }
        public string? Asset { get; set; }
        public bool AssetExists { get; set; }
        public bool Valid { get; set; }
        public string? FileName { get; set; }
        /// <summary>Per-cue gain in decibels. Absent in music-replacer.json means 0 dB.</summary>
        public double GainDb { get; set; }
        public double? DurationSeconds { get; set; }
        public int? SampleRate { get; set; }
        public int? Channels { get; set; }
        public string? Format { get; set; }
        public string? Error { get; set; }
        public IReadOnlyList<string> SharedBy { get; set; } = Array.Empty<string>();
    }

    public sealed class MusicReplacerStateDto
    {
        public string? GameFolderPath { get; set; }
        public string ModuleDirectory { get; set; } = string.Empty;
        public string ConfigPath { get; set; } = string.Empty;
        public string AssetsDirectory { get; set; } = string.Empty;
        public bool ModuleInstalled { get; set; }
        public string ModuleState { get; set; } = "missing";
        public bool NativePresent { get; set; }
        public bool ConfigExists { get; set; }
        public bool ConfigValid { get; set; }
        public string ConfigurationState { get; set; } = "unknown";
        public string? ConfigError { get; set; }
        public int ConfiguredCount { get; set; }
        public int ValidCount { get; set; }
        public int ProblemCount { get; set; }
        public int UnknownCueCount { get; set; }
        public IReadOnlyList<string> UnknownCues { get; set; } = Array.Empty<string>();
        public IReadOnlyList<MusicReplacerCueDto> Cues { get; set; } = Array.Empty<MusicReplacerCueDto>();
    }

    public sealed class MusicReplacerResultDto
    {
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
        public MusicReplacerStateDto? State { get; set; }
    }

    public sealed class MusicReplacerFileInfoDto
    {
        public bool Success { get; set; }
        public string? ErrorMessage { get; set; }
        public string? FileName { get; set; }
        public double? DurationSeconds { get; set; }
        public int? SampleRate { get; set; }
        public int? Channels { get; set; }
        public string? Format { get; set; }
    }
}
