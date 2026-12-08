using Asher.SDK.Logging;
using Microsoft.Xna.Framework.Content;
using System;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// A <see cref="ContentManager"/> whose <c>Load&lt;T&gt;</c> consults the content patch
    /// registry before falling back to the game's own content. Cache, ownership and logging state
    /// live in a <see cref="ReplacementSession"/> owned by this instance.
    /// </summary>
    internal sealed class PatchedContentManager : ContentManager
    {
        // Serializes replacement serving and Unload. XNA/FNA ContentManager itself is not thread-safe,
        // so the game must still serialize Unload with concurrent asset use.
        private readonly object _lifecycleSync = new object();
        private readonly ReplacementSession _session = new ReplacementSession();

        private PatchedContentManager(IServiceProvider serviceProvider, string rootDirectory)
            : base(serviceProvider, rootDirectory)
        {
        }

        /// <summary>
        /// Builds a patched manager that reuses the original instance's public service provider and
        /// root directory. Returns null and logs the reason when either value is unavailable.
        /// </summary>
        public static PatchedContentManager? CreateFrom(object original)
        {
            if (original is not ContentManager contentManager)
            {
                AsherLog.Warning(
                    $"[ContentPatcher] Cannot wrap '{original?.GetType().FullName ?? "null"}': not a ContentManager");
                return null;
            }

            var serviceProvider = contentManager.ServiceProvider;
            if (serviceProvider == null)
            {
                AsherLog.Warning(
                    $"[ContentPatcher] Cannot wrap '{contentManager.GetType().FullName}': " +
                    "ServiceProvider is null");
                return null;
            }

            var rootDirectory = contentManager.RootDirectory;
            if (rootDirectory == null)
            {
                AsherLog.Warning(
                    $"[ContentPatcher] Cannot wrap '{contentManager.GetType().FullName}': " +
                    "RootDirectory is null");
                return null;
            }

            return new PatchedContentManager(serviceProvider, rootDirectory);
        }

        public override T Load<T>(string assetName)
        {
            if (ContentPatchRegistry.TryGetReplacement(assetName, out _, out var filePath))
            {
                lock (_lifecycleSync)
                {
                    var status = _session.TryServe<T>(
                        assetName,
                        filePath,
                        () => ContentAssetLoader.TryLoadReplacement(this, typeof(T), filePath),
                        AsherLog.Info,
                        AsherLog.Warning,
                        AsherLog.Error,
                        out var value,
                        out var conflict);

                    switch (status)
                    {
                        case ReplacementServeStatus.ServedNew:
                        case ReplacementServeStatus.ServedCached:
                            return value;

                        case ReplacementServeStatus.TypeConflict:
                            throw new ContentLoadException(
                                $"ContentPatcher replacement for '{assetName}' was cached as " +
                                $"'{conflict!.GetType().FullName}' and cannot be loaded as '{typeof(T).FullName}'.");

                        default:
                            break;
                    }
                }
            }

            return base.Load<T>(assetName);
        }

        /// <summary>
        /// Clears the replacement cache, disposes owned replacements, then unloads the original
        /// content. The cache/ownership steps are attempted even if one fails, and base.Unload()
        /// always runs. Exceptions are logged and rethrown.
        /// </summary>
        public override void Unload()
        {
            lock (_lifecycleSync)
            {
                try
                {
                    _session.Unload(AsherLog.Info, ex => AsherLog.Error(ex.ToString()));
                }
                finally
                {
                    try
                    {
                        base.Unload();
                    }
                    catch (Exception ex)
                    {
                        AsherLog.Error($"[ContentPatcher] Unload base.Unload failed: {ex}");
                        throw;
                    }
                }
            }
        }
    }
}
