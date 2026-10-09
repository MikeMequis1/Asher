using Microsoft.Xna.Framework.Content;
using System;
using System.Reflection;

namespace Asher.Patching.ContentPatcher
{
    /// <summary>
    /// A <see cref="ContentManager"/> whose <c>Load&lt;T&gt;</c> consults the content patch
    /// registry before falling back to the game's own content.
    /// </summary>
    internal sealed class PatchedContentManager : ContentManager
    {
        private static readonly FieldInfo? ServiceProviderField =
            typeof(ContentManager).GetField("serviceProvider", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly FieldInfo? RootDirectoryField =
            typeof(ContentManager).GetField("rootDirectory", BindingFlags.Instance | BindingFlags.NonPublic);

        private PatchedContentManager(IServiceProvider serviceProvider, string rootDirectory)
            : base(serviceProvider, rootDirectory)
        {
        }

        /// <summary>
        /// Builds a patched manager that reuses the original instance's service provider and
        /// root directory (both private on <see cref="ContentManager"/>).
        /// </summary>
        public static PatchedContentManager? CreateFrom(object original)
        {
            if (original is not ContentManager contentManager)
                return null;

            var serviceProvider = ServiceProviderField?.GetValue(contentManager) as IServiceProvider;
            var rootDirectory = RootDirectoryField?.GetValue(contentManager) as string ?? string.Empty;

            if (serviceProvider == null)
                return null;

            return new PatchedContentManager(serviceProvider, rootDirectory);
        }

        public override T Load<T>(string assetName)
        {
            if (ContentPatchRegistry.TryGetReplacement(assetName, out _, out var filePath))
            {
                var replacement = ContentAssetLoader.TryLoadReplacement(this, typeof(T), filePath);
                if (replacement is T typed)
                    return typed;
            }

            return base.Load<T>(assetName);
        }
    }
}
