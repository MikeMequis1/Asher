using System;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// Texture2D loader. The proven v1 decoding path (<c>ContentAssetLoader</c>) is injected as a
    /// reader so this class stays free of XNA types and is covered by offline tests. The runtime
    /// registration passes <c>ContentAssetLoader.TryLoadReplacement</c>.
    /// </summary>
    public sealed class Texture2DReplacementLoader : IAssetReplacementLoader
    {
        public const string XnaTypeFullName = "Microsoft.Xna.Framework.Graphics.Texture2D";

        private readonly Func<AssetLoadContext, object> _reader;

        public Texture2DReplacementLoader(Func<AssetLoadContext, object> reader)
        {
            _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        }

        public string TypeName => "Texture2D";
        public string AssetTypeFullName => XnaTypeFullName;
        public bool OwnsInstance => true;
        public IReplacementDisposalPolicy DisposalPolicy => null;

        public bool CanLoad(Type assetType) =>
            assetType != null &&
            string.Equals(assetType.FullName, XnaTypeFullName, StringComparison.Ordinal);

        public bool TryLoad(AssetLoadContext context, out object value, out string error)
        {
            value = null;
            error = string.Empty;

            if (context == null)
            {
                error = "load context is missing";
                return false;
            }

            if (!CanLoad(context.AssetType))
            {
                error = "requested type '" + (context.AssetType != null ? context.AssetType.Name : "null") +
                        "' is not Texture2D";
                return false;
            }

            try
            {
                var loaded = _reader(context);
                if (loaded == null)
                {
                    error = "texture could not be created";
                    return false;
                }

                value = loaded;
                return true;
            }
            catch (Exception ex)
            {
                error = "texture load failed: " + ex.Message;
                return false;
            }
        }
    }
}
