namespace Asher.Services.Application.Contracts
{
    public sealed class OptInModuleDto
    {
        public string Id { get; set; } = string.Empty;
        public string FileName { get; set; } = string.Empty;

        /// <summary><c>available</c>, <c>missing</c> or <c>invalid</c>.</summary>
        public string Availability { get; set; } = "missing";

        public bool Installed { get; set; }
        public bool Enabled { get; set; }
    }
}
