namespace Asher.SDK.Logging
{
    /// <summary>
    /// Logging contract used by the SDK, the runtime and mods.
    /// The runtime registers its implementation in <see cref="AsherLog.Logger"/> during initialization.
    /// </summary>
    public interface IAsherLogger
    {
        /// <summary>
        /// Writes an informational message.
        /// </summary>
        /// <param name="message">The message to write.</param>
        void Info(string message);

        /// <summary>
        /// Writes a warning message.
        /// </summary>
        /// <param name="message">The message to write.</param>
        void Warning(string message);

        /// <summary>
        /// Writes an error message.
        /// </summary>
        /// <param name="message">The message to write.</param>
        void Error(string message);
    }
}