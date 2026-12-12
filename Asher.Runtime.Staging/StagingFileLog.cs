using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Asher.Runtime.Staging
{
    /// <summary>
    /// Minimal staging log. Messages are buffered until the session log path exists, then written.
    /// Uses AppendAllText, which the write guard never patches, so it cannot recurse or self-block.
    /// </summary>
    public sealed class StagingFileLog : IStagingLog
    {
        private readonly object _sync = new object();
        private readonly List<string> _pending = new List<string>();
        private string _path;

        public void Attach(string path)
        {
            lock (_sync)
            {
                _path = path;
                if (string.IsNullOrEmpty(path)) return;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    if (_pending.Count > 0)
                    {
                        File.AppendAllText(path, string.Join(Environment.NewLine, _pending) + Environment.NewLine);
                        _pending.Clear();
                    }
                }
                catch
                {
                }
            }
        }

        public void Info(string message) { Write("INFO", message); }
        public void Warn(string message) { Write("WARN", message); }
        public void Error(string message) { Write("ERROR", message); }

        private void Write(string level, string message)
        {
            var line = "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] [" + level + "] " + message;
            lock (_sync)
            {
                if (string.IsNullOrEmpty(_path))
                {
                    _pending.Add(line);
                    if (_pending.Count > 500) _pending.RemoveAt(0);
                    return;
                }

                try
                {
                    File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8);
                }
                catch
                {
                }
            }
        }
    }
}
