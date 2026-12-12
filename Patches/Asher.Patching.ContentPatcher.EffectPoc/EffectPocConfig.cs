using System;
using System.IO;
using System.Web.Script.Serialization;
using Asher.SDK.Logging;

namespace Asher.Patching.ContentPatcher.EffectPoc
{
    internal sealed class EffectPocConfig
    {
        public bool Enabled { get; set; } = true;
        public string Target { get; set; } = "shaders/filter";
        public string Type { get; set; } = "Effect";
        public string FromFile { get; set; } = "assets/filter_poc.fxo";

        public static EffectPocConfig? Load(string gameFolder)
        {
            var path = Path.Combine(gameFolder, "Asher", "patches", "effect-poc.json");
            if (!File.Exists(path))
                return null;

            try
            {
                var serializer = new JavaScriptSerializer();
                return serializer.Deserialize<EffectPocConfig>(File.ReadAllText(path));
            }
            catch (Exception ex)
            {
                AsherLog.Warning("[EffectPoC] config read failed: " + ex.Message);
                return null;
            }
        }
    }
}
