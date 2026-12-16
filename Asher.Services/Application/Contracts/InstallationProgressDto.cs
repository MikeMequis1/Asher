namespace Asher.Services.Application.Contracts
{
    public sealed class InstallationProgressDto
    {
        public double Percentage { get; init; }
        public string Message { get; init; } = string.Empty;
        public string Details { get; init; } = string.Empty;

        /// <summary>Stable step code; the renderer owns the localized wording.</summary>
        public string Code { get; init; } = string.Empty;

        /// <summary>Interpolation values for the localized message.</summary>
        public IReadOnlyDictionary<string, string> Params { get; init; } =
            new Dictionary<string, string>();
    }
}
