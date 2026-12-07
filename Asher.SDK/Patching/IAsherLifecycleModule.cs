namespace Asher.SDK.Patching
{
    /// <summary>
    /// Contract for modules that react to game lifecycle events.
    /// The runtime creates and registers implementations found in mod assemblies.
    /// </summary>
    /// <remarks>
    /// <see cref="OnGameInitialized"/> and <see cref="OnContentLoaded"/> are raised when the runtime can apply
    /// the corresponding hooks on <c>Game1.Initialize</c> and <c>Game1.LoadContent</c>.
    /// <see cref="OnGamePaused"/> and <see cref="OnGameExiting"/> are not raised yet: the pause and exit hooks
    /// are not implemented in the current runtime.
    /// Exceptions thrown by a module are logged by the runtime and do not stop the other modules.
    /// </remarks>
    public interface IAsherLifecycleModule
    {
        /// <summary>
        /// Module name used in logs and messages.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Called after <c>Game1.Initialize()</c> completes, when the corresponding hook is applied.
        /// </summary>
        void OnGameInitialized();

        /// <summary>
        /// Called after <c>Game1.LoadContent()</c> completes, when the corresponding hook is applied.
        /// </summary>
        void OnContentLoaded();

        /// <summary>
        /// Reserved for when the game is paused.
        /// The current runtime does not raise this event yet.
        /// </summary>
        void OnGamePaused();

        /// <summary>
        /// Reserved for when the game is exiting.
        /// The current runtime does not raise this event yet.
        /// </summary>
        void OnGameExiting();
    }
}