#nullable enable annotations

namespace Asher.SDK.Logging
{
    /// <summary>
    /// Static logging facade used by the SDK, the runtime and mods.
    /// Calls are forwarded to the implementation registered in <see cref="Logger"/>.
    /// </summary>
    public static class AsherLog
    {
        /// <summary>
        /// Implementation that receives log messages. The runtime sets it during initialization;
        /// while it is <see langword="null"/>, logging calls have no effect.
        /// </summary>
        public static IAsherLogger? Logger { get; set; }

        /// <summary>
        /// Writes an informational message.
        /// </summary>
        /// <param name="message">The message to write.</param>
        public static void Info(string message) => Logger?.Info(message);

        /// <summary>
        /// Writes a warning message.
        /// </summary>
        /// <param name="message">The message to write.</param>
        public static void Warning(string message) => Logger?.Warning(message);

        /// <summary>
        /// Writes an error message.
        /// </summary>
        /// <param name="message">The message to write.</param>
        public static void Error(string message) => Logger?.Error(message);
    }
}
