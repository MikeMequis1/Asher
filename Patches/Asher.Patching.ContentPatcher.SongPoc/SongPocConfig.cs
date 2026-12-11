using System;
using System.IO;
using System.Web.Script.Serialization;
using Asher.SDK.Logging;

namespace Asher.Patching.ContentPatcher.SongPoc
{
    internal sealed class SongPocConfig
    {
        public bool Enabled { get; set; } = true;
        public string Target { get; set; } = "voice/Narration/narration_000";
        public string Type { get; set; } = "Song";
        public string FromFile { get; set; } = "assets/narration_000.wma";

        // Song.FromUri leaves Duration at zero and rejects paths with spaces. The PoC uses the
        // internal SongReader constructor, so the duration is metadata supplied by the manifest.
        public int DurationMilliseconds { get; set; } = 62000;

        public static SongPocConfig? Load(string gameFolder)
        {
            var path = Path.Combine(gameFolder, "Asher", "patches", "song-poc.json");
            if (!File.Exists(path))
                return null;

            try
            {
                var serializer = new JavaScriptSerializer();
                return serializer.Deserialize<SongPocConfig>(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                AsherLog.Warning("[SongPoC] config read failed: " + ex.Message);
                return null;
            }
        }
    }
}
