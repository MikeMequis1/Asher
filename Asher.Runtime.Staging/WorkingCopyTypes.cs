using System.Collections.Generic;

namespace Asher.Runtime.Staging
{
    public enum GameDistribution
    {
        Unknown,
        Gog,
        Steam
    }

    public sealed class WorkingCopyRequest
    {
        public WorkingCopyRequest(
            string sourceRoot,
            string sessionRoot,
            string destinationRoot,
            string manifestPath,
            string entryExecutableName,
            string realExecutableName)
        {
            SourceRoot = sourceRoot;
            SessionRoot = sessionRoot;
            DestinationRoot = destinationRoot;
            ManifestPath = manifestPath;
            EntryExecutableName = entryExecutableName;
            RealExecutableName = realExecutableName;
            ExcludedRelativePaths = DefaultExclusions;
            MaxPathLength = 240;
        }

        /// <summary>
        /// Exclusions are intentional and each one is justified in the Phase 3 report:
        /// logs are recreated per session, the manager backup is never read at runtime, and the
        /// uninstaller is never invoked while staging.
        /// </summary>
        public static readonly string[] DefaultExclusions =
        {
            "Asher/AsherLogs",
            "Asher/Asher.Backup",
            "Asher/staging.cfg",
            "Asher/Mods/config/gameplay.json",
            "unins000.dat",
            "unins000.exe",
            "unins000.ini",
            "unins000.msg"
        };

        public string SourceRoot { get; private set; }
        public string SessionRoot { get; private set; }
        public string DestinationRoot { get; private set; }
        public string ManifestPath { get; private set; }
        public string EntryExecutableName { get; private set; }
        public string RealExecutableName { get; private set; }
        public IReadOnlyList<string> ExcludedRelativePaths { get; set; }
        public int MaxPathLength { get; set; }

        /// <summary>
        /// Copies only the vanilla game and restores the original executable (from DustAET.real.exe
        /// when the source is already Asher-installed) so a fresh Asher install can be deployed into
        /// the destination. Old Asher runtime/mods, launcher and recovery helpers are skipped.
        /// </summary>
        public bool PrepareForFreshInstall { get; set; }
    }

    public sealed class WorkingCopyResult
    {
        public bool Success { get; set; }
        public string Status { get; set; }
        public string Message { get; set; }
        public GameDistribution Distribution { get; set; }
        public int FilesCopied { get; set; }
        public long BytesCopied { get; set; }
        public string EntryHash { get; set; }
        public string RealExeHash { get; set; }
        public List<string> Ignored { get; set; }
        public List<string> Missing { get; set; }
        public string ManifestPath { get; set; }

        public WorkingCopyResult()
        {
            Status = "failed";
            Message = string.Empty;
            Ignored = new List<string>();
            Missing = new List<string>();
        }
    }

    public interface IWorkingCopyBuilder
    {
        WorkingCopyResult Build(WorkingCopyRequest request);
    }
}
