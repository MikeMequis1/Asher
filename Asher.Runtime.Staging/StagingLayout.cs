using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Asher.Runtime.Staging
{
    public enum StagingSessionState
    {
        Created,
        Preparing,
        Armed,
        Closed,
        Orphaned,
        Failed
    }

    public static class StagingSessionStates
    {
        public static string Format(StagingSessionState state)
        {
            return state.ToString().ToLowerInvariant();
        }

        public static bool TryParse(string value, out StagingSessionState state)
        {
            state = StagingSessionState.Failed;
            if (string.IsNullOrWhiteSpace(value)) return false;
            foreach (StagingSessionState candidate in Enum.GetValues(typeof(StagingSessionState)))
            {
                if (string.Equals(candidate.ToString(), value.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    state = candidate;
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>
    /// Paths for one staging session:
    /// <code>
    /// &lt;staging-root&gt;\&lt;installation-id&gt;\&lt;session-id&gt;\
    ///   game\      working copy (never the real installation)
    ///   saves\     redirected persistence root
    ///   logs\      staging log + seed report + write guard log
    ///   tmp\       session scratch
    ///   manifest.txt
    /// </code>
    /// All paths are absolute, canonical and boundary-checked.
    /// </summary>
    public sealed class StagingLayout
    {
        public const int DefaultMaxPathLength = 220;
        private const int MaxSegmentLength = 64;

        private StagingLayout()
        {
        }

        public string StagingRoot { get; private set; }
        public string InstallationId { get; private set; }
        public string SessionId { get; private set; }
        public string Root { get; private set; }
        public string GameCopyPath { get; private set; }
        public string SavesPath { get; private set; }
        public string LogsPath { get; private set; }
        public string TemporaryPath { get; private set; }
        public string ManifestPath { get; private set; }
        public string SeedReportPath { get; private set; }
        public string WorkingCopyManifestPath { get; private set; }
        public string WriteGuardLogPath { get; private set; }
        public int MaxPathLength { get; private set; }

        public static StagingLayout Create(
            string stagingRoot,
            string installationId,
            string sessionId,
            int maxPathLength)
        {
            var root = StagingPaths.RequireAbsolute(stagingRoot, "staging root");
            if (!StagingPaths.IsValidSegment(installationId))
            {
                throw new StagingPathException("installation id is invalid: " + installationId);
            }
            if (!StagingPaths.IsValidSegment(sessionId))
            {
                throw new StagingPathException("session id is invalid: " + sessionId);
            }

            var layout = new StagingLayout
            {
                StagingRoot = root,
                InstallationId = installationId,
                SessionId = sessionId,
                MaxPathLength = maxPathLength <= 0 ? DefaultMaxPathLength : maxPathLength
            };

            layout.Root = StagingPaths.CombineUnder(root, Path.Combine(installationId, sessionId));
            layout.GameCopyPath = StagingPaths.CombineUnder(layout.Root, "game");
            layout.SavesPath = StagingPaths.CombineUnder(layout.Root, "saves");
            layout.LogsPath = StagingPaths.CombineUnder(layout.Root, "logs");
            layout.TemporaryPath = StagingPaths.CombineUnder(layout.Root, "tmp");
            layout.ManifestPath = StagingPaths.CombineUnder(layout.Root, SessionManifest.FileName);
            layout.SeedReportPath = StagingPaths.CombineUnder(layout.LogsPath, "seed.log");
            layout.WorkingCopyManifestPath = StagingPaths.CombineUnder(layout.Root, "workingcopy.txt");
            layout.WriteGuardLogPath = StagingPaths.CombineUnder(layout.LogsPath, "writeguard.log");
            return layout;
        }

        /// <summary>Container root the game would use, inside the staging saves tree.</summary>
        public string GetContainerRoot(string entryName)
        {
            return StagingPaths.CombineUnder(
                SavesPath,
                Path.Combine("SavedGames", entryName, "Save Files", "Player1"));
        }

        public IReadOnlyList<string> Validate(IPathInspector inspector)
        {
            var errors = new List<string>();
            var paths = new[]
            {
                new KeyValuePair<string, string>("staging root", StagingRoot),
                new KeyValuePair<string, string>("session root", Root),
                new KeyValuePair<string, string>("game copy", GameCopyPath),
                new KeyValuePair<string, string>("saves", SavesPath),
                new KeyValuePair<string, string>("logs", LogsPath),
                new KeyValuePair<string, string>("tmp", TemporaryPath),
                new KeyValuePair<string, string>("manifest", ManifestPath),
                new KeyValuePair<string, string>("working copy manifest", WorkingCopyManifestPath)
            };

            foreach (var entry in paths)
            {
                try
                {
                    StagingPaths.RequireAbsolute(entry.Value, entry.Key);
                    StagingPaths.RequirePathLength(entry.Value, MaxPathLength, entry.Key);
                    if (entry.Key != "staging root" && !StagingPaths.IsUnder(StagingRoot, entry.Value))
                    {
                        errors.Add(entry.Key + " escapes the staging root");
                    }
                    if (inspector != null)
                    {
                        StagingPaths.RequireNoReparsePoints(inspector, entry.Value, entry.Key);
                    }
                }
                catch (StagingPathException ex)
                {
                    errors.Add(ex.Message);
                }
            }

            if (!Path.IsPathRooted(StagingRoot))
            {
                errors.Add("staging root is not absolute");
            }

            return errors;
        }

        public void CreateDirectories()
        {
            Directory.CreateDirectory(GameCopyPath);
            Directory.CreateDirectory(SavesPath);
            Directory.CreateDirectory(LogsPath);
            Directory.CreateDirectory(TemporaryPath);
        }

        public static string NewSessionId(DateTime utcNow, Guid guid)
        {
            var suffix = guid.ToString("N").Substring(0, 8);
            return utcNow.ToString("yyyyMMdd-HHmmss") + "-" + suffix;
        }

        public static string SanitizeInstallationId(string value)
        {
            return StagingPaths.SanitizeSegment(value, MaxSegmentLength);
        }
    }
}

