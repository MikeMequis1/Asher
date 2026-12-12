namespace Asher.Services.Application.Contracts
{
    public sealed class ModuleInstallResultDto
    {
        public bool Success { get; set; }

        /// <summary>Stable code: installed, already_installed, unknown_module, payload_missing, …</summary>
        public string Code { get; set; } = string.Empty;

        public string ErrorMessage { get; set; } = string.Empty;
    }
}
