namespace Asher.SDK.Session
{
    /// <summary>
    /// Normalized game mode exposed by the session state provider.
    /// Values are independent of the game's internal enum.
    /// </summary>
    public enum SessionGameMode
    {
        Unknown = -1,
        MainMenu = 0,
        Game = 1,
        Menu = 2,
        WorldMap = 3,
        Quit = 4,
        UpSell = 5,
        Startup = 6,
        CreditsScroll = 7
    }
}
