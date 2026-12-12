using Asher.ContentPatcher.SongPoc;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Media;
using System;

namespace Asher.Patching.ContentPatcher.SongPoc
{
    /// <summary>
    /// Wraps one game ContentManager. Only the exact configured Song target is served; every other
    /// asset goes through the original manager. The custom Song is owned by the session, not by the
    /// game's ContentManager.
    /// </summary>
    internal sealed class SongPocContentManager : ContentManager
    {
        private readonly SongPocOptions _options;
        private readonly SongReplacementSession _session = new SongReplacementSession();
        private readonly object _sync = new object();

        private SongPocContentManager(
            IServiceProvider serviceProvider,
            string rootDirectory,
            SongPocOptions options)
            : base(serviceProvider, rootDirectory)
        {
            _options = options;
        }

        public static SongPocContentManager? CreateFrom(
            ContentManager? original,
            SongPocOptions options)
        {
            if (original == null || original is SongPocContentManager)
                return null;

            if (original.ServiceProvider == null || original.RootDirectory == null)
                return null;

            return new SongPocContentManager(
                original.ServiceProvider,
                original.RootDirectory,
                options);
        }

        public override T Load<T>(string assetName)
        {
            if (typeof(T) == typeof(Song) && SongTargetMatcher.IsMatch(_options.Plan, assetName))
            {
                lock (_sync)
                {
                    var result = _session.TryServe(
                        _options.Plan,
                        _options.Factory,
                        out var value);

                    if (result.Served && value is T typed)
                    {
                        _options.Info(
                            "[SongPoC] served " + _options.Plan.Target +
                            " (" + result.Status + ")");
                        return typed;
                    }

                    _options.Warning(
                        "[SongPoC] fallback " + _options.Plan.Target + ": " + result.Error);
                }
            }

            return base.Load<T>(assetName);
        }

        public override void Unload()
        {
            lock (_sync)
            {
                try
                {
                    _session.Unload(
                        ex => _options.Warning("[SongPoC] dispose failed: " + ex.Message),
                        _options.Playback,
                        _options.Info);
                }
                finally
                {
                    base.Unload();
                }
            }
        }

        /// <summary>Force release used at process shutdown, even if MediaPlayer still holds it.</summary>
        public void ForceDispose()
        {
            lock (_sync)
            {
                _session.Dispose();
            }
        }
    }
}
