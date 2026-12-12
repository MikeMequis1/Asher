using Asher.SDK.Session;

namespace Asher.Patching.SessionState
{
    internal static class SessionModeMapper
    {
        public static SessionGameMode Map(int? value) =>
            value switch
            {
                0 => SessionGameMode.MainMenu,
                1 => SessionGameMode.Game,
                2 => SessionGameMode.Menu,
                3 => SessionGameMode.WorldMap,
                4 => SessionGameMode.Quit,
                5 => SessionGameMode.UpSell,
                6 => SessionGameMode.Startup,
                7 => SessionGameMode.CreditsScroll,
                _ => SessionGameMode.Unknown
            };
    }
}
