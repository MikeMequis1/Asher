using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Asher.Runtime.Staging
{
    public enum SeedOutcome
    {
        Copied,
        Skipped,
        Missing,
        Conflict,
        HashMismatch,
        Unauthorized,
        Failed
    }

    public sealed class SeedEntry
    {
        public SeedEntry(string fileName, string sourcePath, string destinationPath, SeedOutcome outcome, string detail)
        {
            FileName = fileName;
            SourcePath = sourcePath;
            DestinationPath = destinationPath;
            Outcome = outcome;
            Detail = detail ?? string.Empty;
        }

        public string FileName { get; private set; }
        public string SourcePath { get; private set; }
        public string DestinationPath { get; private set; }
        public SeedOutcome Outcome { get; private set; }
        public string Detail { get; private set; }
    }

    public sealed class SeedReport
    {
        public SeedReport(IReadOnlyList<SeedEntry> entries)
        {
            Entries = entries;
        }

        public IReadOnlyList<SeedEntry> Entries { get; private set; }

        public bool IsUsable
        {
            get
            {
                foreach (var entry in Entries)
                {
                    if (entry.Outcome == SeedOutcome.HashMismatch
                        || entry.Outcome == SeedOutcome.Unauthorized
                        || entry.Outcome == SeedOutcome.Failed)
                    {
                        return false;
                    }
                }
                return true;
            }
        }

        public string ToLog()
        {
            var builder = new StringBuilder();
            foreach (var entry in Entries)
            {
                builder.Append(entry.FileName).Append('=')
                    .Append(entry.Outcome.ToString().ToLowerInvariant());
                if (entry.Detail.Length > 0)
                {
                    builder.Append(" (").Append(entry.Detail).Append(')');
                }
                builder.Append('\n');
            }
            return builder.ToString();
        }
    }

    /// <summary>
    /// Seed policy approved in Phase 1:
    /// source exists + destination absent -> copy and verify SHA-256;
    /// source absent -> Missing, never create an empty file;
    /// destination with same hash -> Skipped;
    /// destination with a different hash -> Conflict, destination preserved;
    /// hash mismatch after copy -> HashMismatch (caller must abort).
    /// </summary>
    public interface ISeedService
    {
        SeedReport Seed(
            IReadOnlyList<SeedFileSpec> files,
            string authorizedSourceRoot,
            StagingLayout layout,
            string entryName);
    }

    public class SeedService : ISeedService
    {
        private readonly IPathInspector _inspector;
        private readonly IStagingLog _log;

        public SeedService(IPathInspector inspector, IStagingLog log)
        {
            _inspector = inspector;
            _log = log;
        }

        public SeedReport Seed(
            IReadOnlyList<SeedFileSpec> files,
            string authorizedSourceRoot,
            StagingLayout layout,
            string entryName)
        {
            var entries = new List<SeedEntry>();
            var destinationRoot = layout.GetContainerRoot(entryName);

            string sourceRoot = null;
            if (!string.IsNullOrWhiteSpace(authorizedSourceRoot))
            {
                try
                {
                    sourceRoot = StagingPaths.Normalize(authorizedSourceRoot);
                    StagingPaths.RequireNoReparsePoints(_inspector, sourceRoot, "seed source");
                }
                catch (StagingPathException ex)
                {
                    Log("seed source rejected: " + ex.Message);
                    sourceRoot = null;
                }
            }

            foreach (var spec in files ?? new SeedFileSpec[0])
            {
                entries.Add(SeedOne(spec, sourceRoot, destinationRoot, layout));
            }

            return new SeedReport(entries);
        }

        private SeedEntry SeedOne(SeedFileSpec spec, string sourceRoot, string destinationRoot, StagingLayout layout)
        {
            string destination;
            try
            {
                destination = StagingPaths.CombineUnder(destinationRoot, spec.FileName);
                if (!StagingPaths.IsUnder(layout.SavesPath, destination))
                {
                    return new SeedEntry(spec.FileName, spec.SourcePath, destination, SeedOutcome.Unauthorized,
                        "destination escapes the session saves root");
                }
            }
            catch (StagingPathException ex)
            {
                return new SeedEntry(spec.FileName, spec.SourcePath, string.Empty, SeedOutcome.Unauthorized, ex.Message);
            }

            string source;
            try
            {
                source = StagingPaths.Normalize(spec.SourcePath);
            }
            catch (StagingPathException ex)
            {
                return new SeedEntry(spec.FileName, spec.SourcePath, destination, SeedOutcome.Unauthorized, ex.Message);
            }

            if (sourceRoot == null || !StagingPaths.IsUnder(sourceRoot, source))
            {
                return new SeedEntry(spec.FileName, source, destination, SeedOutcome.Unauthorized,
                    "source is outside the authorized seed root");
            }

            if (!File.Exists(source))
            {
                return new SeedEntry(spec.FileName, source, destination, SeedOutcome.Missing, "source absent");
            }

            var sourceHash = Hash(source);
            if (File.Exists(destination))
            {
                var destinationHash = Hash(destination);
                if (string.Equals(sourceHash, destinationHash, StringComparison.OrdinalIgnoreCase))
                {
                    return new SeedEntry(spec.FileName, source, destination, SeedOutcome.Skipped, "identical");
                }

                return new SeedEntry(spec.FileName, source, destination, SeedOutcome.Conflict,
                    "destination kept (different content)");
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                CopyFile(source, destination);
            }
            catch (Exception ex)
            {
                return new SeedEntry(spec.FileName, source, destination, SeedOutcome.Failed, ex.GetType().Name);
            }

            var copiedHash = Hash(destination);
            if (!string.Equals(sourceHash, copiedHash, StringComparison.OrdinalIgnoreCase))
            {
                return new SeedEntry(spec.FileName, source, destination, SeedOutcome.HashMismatch,
                    "source and destination hashes differ");
            }

            return new SeedEntry(spec.FileName, source, destination, SeedOutcome.Copied, sourceHash);
        }

        /// <summary>Overridable so tests can simulate a copy that corrupts the destination.</summary>
        protected virtual void CopyFile(string source, string destination)
        {
            File.Copy(source, destination, false);
        }

        public static string Hash(string path)
        {
            using (var sha = SHA256.Create())
            using (var stream = File.OpenRead(path))
            {
                var hash = sha.ComputeHash(stream);
                var builder = new StringBuilder(hash.Length * 2);
                foreach (var value in hash) builder.Append(value.ToString("x2"));
                return builder.ToString();
            }
        }

        private void Log(string message)
        {
            if (_log != null) _log.Warn("[seed] " + message);
        }
    }
}

