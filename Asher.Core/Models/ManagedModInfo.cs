namespace Asher.Core.Models
{
    public class ManagedModInfo
    {
        public string FileName { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public bool IsEnabled { get; set; }
        public string? ModuleId { get; set; }
        /// <summary>enabled | disabled | invalid | missing | unavailable</summary>
        public string State { get; set; } = "enabled";
        public string? ReasonCode { get; set; }
        public string? Reason { get; set; }
        public string? AssemblyName { get; set; }
        public string? Version { get; set; }
    }
}
