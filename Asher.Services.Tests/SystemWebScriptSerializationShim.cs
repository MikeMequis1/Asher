using System.Text.Json;

namespace System.Web.Script.Serialization
{
    /// <summary>
    /// Test-only stand-in for the .NET Framework serializer used by the mod. Keeps the linked
    /// production sources compiling on net8 while exercising the same typed contracts.
    /// </summary>
    internal sealed class JavaScriptSerializer
    {
        private static readonly JsonSerializerOptions Options = new()
        {
            PropertyNameCaseInsensitive = true
        };

        public int MaxJsonLength { get; set; } = int.MaxValue;

        public T? Deserialize<T>(string input) => JsonSerializer.Deserialize<T>(input, Options);
    }
}

