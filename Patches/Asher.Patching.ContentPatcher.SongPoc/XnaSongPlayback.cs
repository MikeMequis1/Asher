using System;
using Asher.ContentPatcher.SongPoc;
using Microsoft.Xna.Framework.Media;

namespace Asher.Patching.ContentPatcher.SongPoc
{
    /// <summary>
    /// Read-only MediaPlayer view. "IsPlaying" means the song is still in use (Playing or Paused),
    /// so the session must not dispose it yet.
    /// </summary>
    internal sealed class XnaSongPlayback : ISongPlayback
    {
        public bool IsActive(object song)
        {
            if (song == null)
                return false;

            try
            {
                return ReferenceEquals(MediaPlayer.Queue.ActiveSong, song);
            }
            catch
            {
                return false;
            }
        }

        public bool IsPlaying
        {
            get
            {
                try
                {
                    return MediaPlayer.State == MediaState.Playing
                           || MediaPlayer.State == MediaState.Paused;
                }
                catch
                {
                    return false;
                }
            }
        }
    }
}
