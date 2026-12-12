using System;
using Asher.ContentPatcher.SongPoc;
using Microsoft.Xna.Framework.Media;

namespace Asher.Patching.ContentPatcher.SongPoc
{
    internal sealed class XnaSongMetadata : ISongMetadata
    {
        private XnaSongMetadata(string name, TimeSpan duration)
        {
            Name = name;
            Duration = duration;
        }

        public string Name { get; }
        public TimeSpan Duration { get; }

        public static XnaSongMetadata From(Song song, TimeSpan fallbackDuration)
        {
            if (song == null)
                throw new ArgumentNullException(nameof(song));

            var duration = song.Duration > TimeSpan.Zero
                ? song.Duration
                : fallbackDuration;

            return new XnaSongMetadata(song.Name, duration);
        }
    }
}
