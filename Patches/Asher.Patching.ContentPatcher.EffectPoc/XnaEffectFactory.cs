using Asher.ContentPatcher.EffectPoc;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using System;

namespace Asher.Patching.ContentPatcher.EffectPoc
{
    internal sealed class XnaEffectFactory : IEffectFactory
    {
        private readonly ContentManager _manager;

        public XnaEffectFactory(ContentManager manager)
        {
            _manager = manager ?? throw new ArgumentNullException(nameof(manager));
        }

        public IEffectHandle Create(byte[] bytes)
        {
            var service = _manager.ServiceProvider.GetService(typeof(IGraphicsDeviceService)) as IGraphicsDeviceService;
            var device = service?.GraphicsDevice;
            if (device == null)
                throw new InvalidOperationException("GraphicsDevice is unavailable");

            var effect = new Effect(device, bytes);
            return new XnaEffectHandle(effect);
        }
    }

    internal sealed class XnaEffectHandle : IEffectHandle
    {
        private readonly Effect _effect;

        public XnaEffectHandle(Effect effect)
        {
            _effect = effect ?? throw new ArgumentNullException(nameof(effect));
            Metadata = XnaEffectMetadata.From(effect);
        }

        public object Value => _effect;
        public IEffectMetadata Metadata { get; }
        public void Dispose() => _effect.Dispose();
    }
}
