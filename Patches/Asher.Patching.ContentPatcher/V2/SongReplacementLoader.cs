using System;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// Song loader adapted from the validated Song PoC: WMA/ASF or MP3 header check, duration from
    /// manifest metadata (the internal Song constructor does not probe the file), and a disposal
    /// policy that keeps the Song alive while MediaPlayer still references it.
    /// </summary>
    public sealed class SongReplacementLoader : IAssetReplacementLoader
    {
        public const string XnaTypeFullName = "Microsoft.Xna.Framework.Media.Song";
        public const string DurationMetadataKey = "durationMilliseconds";
        public const long DefaultDurationMilliseconds = 62000;

        private readonly ISongAssetFactory _factory;
        private readonly SongDisposalPolicy _disposalPolicy;

        public SongReplacementLoader(ISongAssetFactory factory, ISongPlayback playback)
        {
            _factory = factory ?? throw new ArgumentNullException(nameof(factory));
            _disposalPolicy = new SongDisposalPolicy(
                playback ?? throw new ArgumentNullException(nameof(playback)));
        }

        public string TypeName => "Song";
        public string AssetTypeFullName => XnaTypeFullName;
        public bool OwnsInstance => true;
        public IReplacementDisposalPolicy DisposalPolicy => _disposalPolicy;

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
                        "' is not Song";
                return false;
            }

            var duration = DefaultDurationMilliseconds;
            if (context.Metadata != null && context.Metadata.ContainsKey(DurationMetadataKey))
            {
                long configured;
                if (!AssetMetadata.TryGetInt64(context.Metadata, DurationMetadataKey, out configured))
                {
                    error = "'" + DurationMetadataKey + "' must be a number";
                    return false;
                }

                if (configured <= 0)
                {
                    error = "'" + DurationMetadataKey + "' must be greater than zero";
                    return false;
                }

                duration = configured;
            }

            if (!SongAudioSignature.IsSupported(context.FilePath))
            {
                error = "unsupported or invalid audio file: " + context.FilePath;
                return false;
            }

            try
            {
                var song = _factory.Create(context.FilePath, TimeSpan.FromMilliseconds(duration));
                if (song == null)
                {
                    error = "song factory returned null";
                    return false;
                }

                value = song;
                return true;
            }
            catch (Exception ex)
            {
                error = "song load failed: " + ex.Message;
                return false;
            }
        }
    }

    /// <summary>Defers disposal while the song is the active MediaPlayer song during playback.</summary>
    public sealed class SongDisposalPolicy : IReplacementDisposalPolicy
    {
        private readonly ISongPlayback _playback;

        public SongDisposalPolicy(ISongPlayback playback)
        {
            _playback = playback ?? throw new ArgumentNullException(nameof(playback));
        }

        public bool CanDispose(object instance)
        {
            if (instance == null)
                return true;

            return !(_playback.IsPlaying && _playback.IsActive(instance));
        }
    }
}
