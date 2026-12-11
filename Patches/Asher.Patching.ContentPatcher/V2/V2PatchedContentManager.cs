using Asher.SDK.Logging;
using Microsoft.Xna.Framework.Content;
using System;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// v2 manager wrapper. Selected only when a <c>content-v2.json</c> manifest activated v2 at
    /// Apply time; the v1 <see cref="PatchedContentManager"/> is left untouched and remains the
    /// default. Assets are resolved through the v2 loader registry.
    /// </summary>
    internal sealed class V2PatchedContentManager : ContentManager
    {
        private readonly object _lifecycleSync = new object();
        private readonly string _managerId = ContentManagerIdentity.Next();
        private readonly V2ReplacementSession _session;

        private V2PatchedContentManager(IServiceProvider serviceProvider, string rootDirectory)
            : base(serviceProvider, rootDirectory)
        {
            _session = new V2ReplacementSession(_managerId);
        }

        public static V2PatchedContentManager CreateFrom(object original)
        {
            var contentManager = original as ContentManager;
            if (contentManager == null)
            {
                AsherLog.Warning(
                    "[ContentPatcherV2] Cannot wrap '" +
                    (original != null ? original.GetType().FullName : "null") + "': not a ContentManager");
                return null;
            }

            if (contentManager.ServiceProvider == null)
            {
                AsherLog.Warning(
                    "[ContentPatcherV2] Cannot wrap '" + contentManager.GetType().FullName +
                    "': ServiceProvider is null");
                return null;
            }

            if (contentManager.RootDirectory == null)
            {
                AsherLog.Warning(
                    "[ContentPatcherV2] Cannot wrap '" + contentManager.GetType().FullName +
                    "': RootDirectory is null");
                return null;
            }

            var wrapped = new V2PatchedContentManager(contentManager.ServiceProvider, contentManager.RootDirectory);
            AsherLog.Info(
                "[ContentPatcherV2] Manager wrapped managerId=" + wrapped._managerId +
                " root='" + contentManager.RootDirectory + "'");
            return wrapped;
        }

        public override T Load<T>(string assetName)
        {
            AssetReplacementEntry entry;
            if (ContentPatcherV2Runtime.TryGetEntry(assetName, out entry))
            {
                lock (_lifecycleSync)
                {
                    T value;
                    object conflict;
                    var status = _session.TryServe<T>(
                        assetName,
                        entry,
                        ContentPatcherV2Runtime.Loaders,
                        this,
                        AsherLog.Info,
                        AsherLog.Warning,
                        AsherLog.Error,
                        out value,
                        out conflict);

                    switch (status)
                    {
                        case V2ServeStatus.ServedNew:
                        case V2ServeStatus.ServedCached:
                            return value;

                        case V2ServeStatus.TypeConflict:
                            throw new ContentLoadException(
                                "ContentPatcher v2 replacement for '" + assetName + "' was cached as '" +
                                conflict.GetType().FullName + "' and cannot be loaded as '" +
                                typeof(T).FullName + "'.");

                        default:
                            break;
                    }
                }
            }

            return base.Load<T>(assetName);
        }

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
                        AsherLog.Error("[ContentPatcherV2] Unload base.Unload failed: " + ex);
                        throw;
                    }
                }
            }
        }
    }
}
