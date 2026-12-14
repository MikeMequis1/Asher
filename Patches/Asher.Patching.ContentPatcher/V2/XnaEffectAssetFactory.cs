using System;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// Production factory: resolves GraphicsDevice through the content manager's
    /// IGraphicsDeviceService and constructs the Effect from XNA container bytes, exactly as the
    /// validated Effect PoC does. No shader compilation happens here.
    /// </summary>
    internal sealed class XnaEffectAssetFactory : IEffectAssetFactory
    {
        public IEffectAssetHandle Create(object contentManager, byte[] containerBytes)
        {
            var manager = contentManager as ContentManager;
            if (manager == null)
                throw new InvalidOperationException("ContentManager is unavailable");

            var service = manager.ServiceProvider != null
                ? manager.ServiceProvider.GetService(typeof(IGraphicsDeviceService)) as IGraphicsDeviceService
                : null;
            var device = service != null ? service.GraphicsDevice : null;
            if (device == null)
                throw new InvalidOperationException("GraphicsDevice is unavailable");

            var effect = new Effect(device, containerBytes);
            return new XnaEffectAssetHandle(effect);
        }
    }

    internal sealed class XnaEffectAssetHandle : IEffectAssetHandle
    {
        private readonly Effect _effect;

        public XnaEffectAssetHandle(Effect effect)
        {
            _effect = effect ?? throw new ArgumentNullException(nameof(effect));
            try
            {
                Metadata = XnaEffectMetadata.From(effect);
            }
            catch
            {
                effect.Dispose();
                throw;
            }
        }

        public object Value => _effect;
        public IEffectMetadata Metadata { get; }

        public void Dispose() => _effect.Dispose();
    }
}
