using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Asher.SDK.Logging;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>Low-volume structured log for the MusicReplacer module.</summary>
    public static class MusicReplacerLog
    {
        private static readonly object Sync = new object();
        private static string _path;

        public static void Init(string path)
        {
            _path = path;
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                File.AppendAllText(path,
                    "=== Asher MusicReplacer module " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture) + " ===\r\n",
                    Encoding.UTF8);
            }
            catch { }
        }

        public static void Write(string evt, string cue, string result, string reason)
        {
            string line = string.Format(CultureInfo.InvariantCulture,
                "[{0}] thread={1} event={2} cue={3} result={4} reason={5}",
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture),
                Thread.CurrentThread.ManagedThreadId, evt, cue ?? "<null>", result, reason ?? string.Empty);
            lock (Sync)
            {
                try
                {
                    if (!string.IsNullOrEmpty(_path))
                        File.AppendAllText(_path, line + "\r\n", Encoding.UTF8);
                }
                catch { }
            }
            AsherLog.Info("[MusicReplacer] " + line);
        }
    }
}
