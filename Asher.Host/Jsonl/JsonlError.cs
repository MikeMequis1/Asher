namespace Asher.Host.Jsonl
{
    internal sealed class JsonlError
    {
        public string Code { get; init; } = string.Empty;
        public string Message { get; init; } = string.Empty;
        public Dictionary<string, string>? Params { get; init; }
        public string? Details { get; init; }
    }
}
