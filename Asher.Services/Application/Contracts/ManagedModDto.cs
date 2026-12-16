namespace Asher.Services.Application.Contracts
{
    public sealed class ManagedModDto
    {
        public string FileName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool IsEnabled { get; set; }
        public string? ModuleId { get; set; }
        public string State { get; set; } = "enabled";
        public string? ReasonCode { get; set; }
        public string? Reason { get; set; }
        public string? AssemblyName { get; set; }
        public string? Version { get; set; }
    }
}
