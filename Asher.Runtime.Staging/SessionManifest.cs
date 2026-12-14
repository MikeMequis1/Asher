using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Session manifest: small, ordered key=value document. Kept deliberately simple so it stays
    /// readable without a JSON dependency and is test-friendly on both net472 and net8.
    /// </summary>
    public sealed class SessionManifest
    {
        public const string FileName = "manifest.txt";

        private readonly List<string> _order = new List<string>();
        private readonly Dictionary<string, string> _values =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string this[string key]
        {
            get
            {
                string value;
                return _values.TryGetValue(key, out value) ? value : null;
            }
        }

        public StagingSessionState Status
        {
            get
            {
                StagingSessionState state;
                return StagingSessionStates.TryParse(this["status"], out state) ? state : StagingSessionState.Failed;
            }
            set { Set("status", StagingSessionStates.Format(value)); }
        }

        public void Set(string key, string value)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("key is required", "key");
            if (!_values.ContainsKey(key)) _order.Add(key);
            _values[key] = value ?? string.Empty;
        }

        public bool TryGet(string key, out string value)
        {
            return _values.TryGetValue(key, out value);
        }

        public void Save(string path)
        {
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var builder = new StringBuilder();
            foreach (var key in _order)
            {
                builder.Append(key).Append('=').Append(Escape(_values[key])).Append('\n');
            }

            // Write-then-replace so a crash cannot leave a half-written manifest in place of a good one.
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, builder.ToString(), Encoding.UTF8);
                if (File.Exists(path))
                    File.Replace(temporary, path, null);
                else
                    File.Move(temporary, path);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    try { File.Delete(temporary); } catch { }
                }
            }
        }

        public static SessionManifest Load(string path)
        {
            var manifest = new SessionManifest();
            if (!File.Exists(path)) return manifest;

            foreach (var raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                if (string.IsNullOrWhiteSpace(raw)) continue;
                var separator = raw.IndexOf('=');
                if (separator <= 0) continue;
                manifest.Set(raw.Substring(0, separator), Unescape(raw.Substring(separator + 1)));
            }

            return manifest;
        }

        private static string Escape(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return value.Replace("\\", "\\\\").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static string Unescape(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var builder = new StringBuilder(value.Length);
            for (var i = 0; i < value.Length; i++)
            {
                var ch = value[i];
                if (ch == '\\' && i + 1 < value.Length)
                {
                    var next = value[++i];
                    switch (next)
                    {
                        case 'r': builder.Append('\r'); break;
                        case 'n': builder.Append('\n'); break;
                        default: builder.Append(next); break;
                    }
                    continue;
                }
                builder.Append(ch);
            }
            return builder.ToString();
        }

        public SessionManifest Clone()
        {
            var clone = new SessionManifest();
            foreach (var key in _order)
            {
                clone.Set(key, _values[key]);
            }
            return clone;
        }

        public static SessionManifest Create(StagingLayout layout, string installationPath, string entryName)
        {
            var manifest = new SessionManifest();
            manifest.Set("session", layout.SessionId);
            manifest.Set("installation_id", layout.InstallationId);
            manifest.Set("installation_path", installationPath ?? string.Empty);
            manifest.Set("entry_name", entryName ?? string.Empty);
            manifest.Set("session_root", layout.Root);
            manifest.Set("game_copy", layout.GameCopyPath);
            manifest.Set("saves_root", layout.SavesPath);
            manifest.Set("logs_root", layout.LogsPath);
            manifest.Set("tmp_root", layout.TemporaryPath);
            manifest.Set("created_utc", DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            manifest.Status = StagingSessionState.Created;
            return manifest;
        }
    }
}
