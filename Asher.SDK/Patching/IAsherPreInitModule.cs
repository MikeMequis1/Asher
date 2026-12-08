namespace Asher.SDK.Patching
{
    /// <summary>
    /// Contract for modules that run before patches are applied.
    /// Use it for initial configuration, setting flags or preparing state.
    /// </summary>
    /// <remarks>
    /// The runtime runs each module during bootstrap, before loading patch modules.
    /// Exceptions are logged by the runtime and do not stop the other modules.
    /// </remarks>
    public interface IAsherPreInitModule
    {
        /// <summary>
        /// Module name used in logs and messages.
        /// </summary>
        string Name { get; }

        /// <summary>
        /// Runs the pre-initialization logic before any patch is applied.
        /// </summary>
        void Execute();
    }
}