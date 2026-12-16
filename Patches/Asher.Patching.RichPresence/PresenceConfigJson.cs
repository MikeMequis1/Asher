using System.Web.Script.Serialization;

namespace Asher.Patching.RichPresence
{
    /// <summary>Production JSON reader; kept separate so tests can exercise the parser without it.</summary>
    internal static class PresenceConfigJson
    {
        public static PresenceConfigLoadResult Load(string gameFolder) =>
            PresenceConfig.Load(
                gameFolder,
                json => new JavaScriptSerializer().Deserialize<PresenceConfig.GameplayConfig>(json));
    }
}
