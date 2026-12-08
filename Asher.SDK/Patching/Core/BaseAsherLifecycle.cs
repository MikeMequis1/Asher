#nullable enable annotations

using Asher.SDK.Logging;
using Asher.SDK.Patching;
using System.Reflection;

namespace Asher.SDK.Patching.Core
{
    /// <summary>
    /// Base class for lifecycle modules, with default event implementations.
    /// </summary>
    public abstract class BaseAsherLifecycle : IAsherLifecycleModule
    {
        /// <summary>
        /// Module name. Defaults to the <see cref="AsherModAttribute.DisplayName"/> of the concrete type's assembly.
        /// </summary>
        public virtual string Name => AsherModMetadata.GetDisplayName(GetType());

        /// <summary>
        /// Prefix used in log messages. Defaults to the module name in brackets.
        /// </summary>
        protected virtual string LogTag => $"[{Name}]";

        /// <summary>
        /// When <see langword="true"/>, event methods automatically write an informational message.
        /// When <see langword="false"/>, only overridden logic runs. Defaults to <see langword="false"/>.
        /// </summary>
        protected virtual bool EnableAutoLogging => false;

        /// <summary>
        /// Called after <c>Game1.Initialize()</c> completes, when the corresponding hook is applied.
        /// The base implementation writes a message only when <see cref="EnableAutoLogging"/> is true.
        /// </summary>
        public virtual void OnGameInitialized()
        {
            if (EnableAutoLogging)
                AsherLog.Info($"{LogTag} Game initialized");
        }

        /// <summary>
        /// Called after <c>Game1.LoadContent()</c> completes, when the corresponding hook is applied.
        /// The base implementation writes a message only when <see cref="EnableAutoLogging"/> is true.
        /// </summary>
        public virtual void OnContentLoaded()
        {
            if (EnableAutoLogging)
                AsherLog.Info($"{LogTag} Content loaded");
        }

        /// <summary>
        /// Reserved for when the game is paused. The current runtime does not raise this event yet;
        /// the base implementation writes a message only when <see cref="EnableAutoLogging"/> is true.
        /// </summary>
        public virtual void OnGamePaused()
        {
            if (EnableAutoLogging)
                AsherLog.Info($"{LogTag} Game paused");
        }

        /// <summary>
        /// Reserved for when the game is exiting. The current runtime does not raise this event yet;
        /// the base implementation writes a message only when <see cref="EnableAutoLogging"/> is true.
        /// </summary>
        public virtual void OnGameExiting()
        {
            if (EnableAutoLogging)
                AsherLog.Info($"{LogTag} Game exiting");
        }
    }

    /// <summary>
    /// Base class for lifecycles that monitor conditional patches.
    /// Provides helpers to check whether the associated patch is enabled.
    /// </summary>
    /// <typeparam name="TPatch">
    /// Patch type. It must expose a public static <c>Enabled</c> property of type <see cref="bool"/>.
    /// </typeparam>
    public abstract class BaseAsherPatchLifecycle<TPatch> : BaseAsherLifecycle where TPatch : class
    {
        /// <summary>
        /// Indicates whether the associated patch is enabled by reading the public static <c>Enabled</c>
        /// property of <typeparamref name="TPatch"/>. Returns <see langword="false"/> when the property does not exist.
        /// </summary>
        protected bool IsPatchEnabled
        {
            get
            {
                var enabledProperty = typeof(TPatch).GetProperty("Enabled",
                    BindingFlags.Public | BindingFlags.Static);

                return enabledProperty != null && (bool)enabledProperty.GetValue(null)!;
            }
        }

        /// <summary>
        /// Runs <paramref name="action"/> only when the patch is enabled.
        /// When disabled, writes <paramref name="notEnabledMessage"/> if provided and returns.
        /// </summary>
        /// <param name="action">Action to run when the patch is enabled.</param>
        /// <param name="notEnabledMessage">
        /// Optional message written when the patch is disabled; <see langword="null"/> writes nothing.
        /// </param>
        /// <remarks>
        /// Exceptions thrown by <paramref name="action"/> are logged and not rethrown.
        /// </remarks>
        protected void ExecuteIfEnabled(System.Action action, string? notEnabledMessage = null)
        {
            if (!IsPatchEnabled)
            {
                if (notEnabledMessage != null)
                    AsherLog.Info($"{LogTag} {notEnabledMessage}");
                return;
            }

            try
            {
                action();
            }
            catch (System.Exception ex)
            {
                AsherLog.Error($"{LogTag} Erro: {ex.Message}");
            }
        }
    }
}