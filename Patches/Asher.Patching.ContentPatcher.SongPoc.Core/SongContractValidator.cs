using System;

namespace Asher.ContentPatcher.SongPoc
{
    public interface ISongMetadata
    {
        string Name { get; }
        TimeSpan Duration { get; }
    }

    public sealed class SongValidationResult
    {
        private SongValidationResult(bool isValid, string? error)
        {
            IsValid = isValid;
            Error = error;
        }

        public bool IsValid { get; }
        public string? Error { get; }

        public static SongValidationResult Valid() => new SongValidationResult(true, null);
        public static SongValidationResult Invalid(string error) => new SongValidationResult(false, error);
    }

    public static class SongContractValidator
    {
        public static SongValidationResult Validate(ISongMetadata? metadata)
        {
            if (metadata == null)
                return SongValidationResult.Invalid("song metadata is required");

            if (string.IsNullOrWhiteSpace(metadata.Name))
                return SongValidationResult.Invalid("song name is empty");

            if (metadata.Duration <= TimeSpan.Zero)
                return SongValidationResult.Invalid("song duration is not available");

            return SongValidationResult.Valid();
        }
    }
}
