using Asher.ContentPatcher.EffectPoc;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Graphics;
using System;
using System.IO;

namespace Asher.Patching.ContentPatcher.EffectPoc
{
    internal sealed class EffectPocContentManager : ContentManager
    {
        private readonly EffectPocOptions _options;
        private readonly EffectReplacementSession _session = new EffectReplacementSession();
        private readonly object _sync = new object();
        private readonly XnaEffectFactory _factory;

        private EffectPocContentManager(
            IServiceProvider serviceProvider,
            string rootDirectory,
            EffectPocOptions options)
            : base(serviceProvider, rootDirectory)
        {
            _options = options;
            _factory = new XnaEffectFactory(this);
        }

        public static EffectPocContentManager? CreateFrom(
            ContentManager? original,
            EffectPocOptions options)
        {
            if (original == null || original is EffectPocContentManager)
                return null;

            if (original.ServiceProvider == null || original.RootDirectory == null)
                return null;

            return new EffectPocContentManager(original.ServiceProvider, original.RootDirectory, options);
        }

        public override T Load<T>(string assetName)
        {
            if (typeof(T) == typeof(Effect))
            {
                var normalized = EffectReplacementPlanner.NormalizeTarget(assetName);
                if (string.Equals(normalized, _options.Plan.Target, StringComparison.OrdinalIgnoreCase))
                {
                    lock (_sync)
                    {
                        var result = _session.TryServe(
                            _options.Plan,
                            () => File.ReadAllBytes(_options.Plan.FullPath),
                            _factory,
                            out var value);

                        if (result.Served && value is T typed)
                        {
                            _options.Info("[EffectPoC] served " + normalized + " (" + result.Status + ")");
                            return typed;
                        }

                        _options.Warning("[EffectPoC] fallback " + normalized + ": " + result.Error);
                    }
                }
            }

            return base.Load<T>(assetName);
        }

        public override void Unload()
        {
            lock (_sync)
            {
                _session.Unload(ex => _options.Warning("[EffectPoC] dispose failed: " + ex.Message));
                base.Unload();
            }
        }
    }
}
