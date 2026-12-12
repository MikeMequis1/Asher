using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Staging feature flag and configuration, read from a key=value file.
    /// Absent, empty or invalid content means disabled: the normal launcher path is untouched.
    /// </summary>
    public sealed class StagingOptions
    {
        public const string FileName = "staging.cfg";
        public const string DefaultFolderName = "asher-staging";

        private static readonly int[] NoSlots = new int[0];

        private StagingOptions()
        {
            SeedSlots = NoSlots;
            ShowUi = true;
        }

        public bool Enabled { get; private set; }
        public string StagingRoot { get; private set; }
        public string SeedSourceRoot { get; private set; }
        public int[] SeedSlots { get; private set; }
        public string InstallationIdOverride { get; private set; }
        public bool ShowUi { get; private set; }
        public bool AllowRuntimeLaunch { get; private set; }
        public string SourcePath { get; private set; }

        public static StagingOptions Disabled()
        {
            return new StagingOptions { Enabled = false };
        }

        public static string DefaultStagingRoot()
        {
            // Short by design: the Phase 1 MAX_PATH finding applies to every file under the session.
            return Path.Combine(Path.GetTempPath(), DefaultFolderName);
        }

        /// <summary>Loads the flag. Missing file, read error or invalid content is disabled.</summary>
        public static StagingOptions Load(string path, string defaultRoot)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return Disabled();
            }

            try
            {
                return Parse(File.ReadAllLines(path), defaultRoot, path);
            }
            catch (Exception)
            {
                return Disabled();
            }
        }

        public static StagingOptions Parse(IEnumerable<string> lines, string defaultRoot, string sourcePath)
        {
            var options = new StagingOptions
            {
                SourcePath = sourcePath,
                StagingRoot = string.IsNullOrWhiteSpace(defaultRoot) ? DefaultStagingRoot() : defaultRoot,
                ShowUi = true
            };

            var enabledValue = (string)null;
            foreach (var raw in lines ?? new string[0])
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var line = raw.Trim();
                if (line.StartsWith("#", StringComparison.Ordinal) || line.StartsWith(";", StringComparison.Ordinal)) continue;

                var separator = line.IndexOf('=');
                if (separator <= 0) continue;
                var key = line.Substring(0, separator).Trim().ToLowerInvariant();
                var value = line.Substring(separator + 1).Trim();

                switch (key)
                {
                    case "enabled":
                        enabledValue = value;
                        break;
                    case "root":
                        if (value.Length > 0) options.StagingRoot = value;
                        break;
                    case "seed_source":
                        if (value.Length > 0) options.SeedSourceRoot = value;
                        break;
                    case "seed_slots":
                        options.SeedSlots = ParseSlots(value);
                        break;
                    case "installation_id":
                        if (value.Length > 0) options.InstallationIdOverride = value;
                        break;
                    case "show_ui":
                        options.ShowUi = !string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);
                        break;
                    case "allow_runtime_launch":
                        // Second, independent gate. Never enabled implicitly.
                        options.AllowRuntimeLaunch = string.Equals(value, "true", StringComparison.OrdinalIgnoreCase);
                        break;
                }
            }

            options.Enabled = string.Equals(enabledValue, "true", StringComparison.OrdinalIgnoreCase)
                              || string.Equals(enabledValue, "yes", StringComparison.OrdinalIgnoreCase);
            return options;
        }

        private static int[] ParseSlots(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return NoSlots;
            var slots = new List<int>();
            foreach (var part in value.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int slot;
                if (int.TryParse(part.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out slot) && slot >= 0)
                {
                    slots.Add(slot);
                }
                else
                {
                    return NoSlots;
                }
            }
            return slots.ToArray();
        }
    }
}
