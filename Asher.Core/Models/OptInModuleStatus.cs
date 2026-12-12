namespace Asher.Core.Models
{
    /// <summary>Presence of an opt-in module in the payload and in the active installation.</summary>
    public sealed class OptInModuleStatus
    {
        public string Id { get; set; } = string.Empty;

        public string FileName { get; set; } = string.Empty;

        /// <summary><c>available</c>, <c>missing</c> or <c>invalid</c> (payload source state).</summary>
        public string Availability { get; set; } = "missing";

        public bool Installed { get; set; }

        public bool Enabled { get; set; }
    }

    /// <summary>Outcome of installing an opt-in module, with a stable code for the UI.</summary>
    public sealed class ModuleInstallResult
    {
        public bool Success { get; set; }

        public string Code { get; set; } = string.Empty;

        public string Message { get; set; } = string.Empty;

        public static ModuleInstallResult Ok(string code) =>
            new ModuleInstallResult { Success = true, Code = code };

        public static ModuleInstallResult Fail(string code, string message) =>
            new ModuleInstallResult { Success = false, Code = code, Message = message };
    }
}
