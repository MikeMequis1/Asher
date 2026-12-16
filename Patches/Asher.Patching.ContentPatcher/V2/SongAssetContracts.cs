using System;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>Creates the XNA Song object. Production uses the reflection factory; tests fake it.</summary>
    public interface ISongAssetFactory
    {
        object Create(string path, TimeSpan duration);
    }

    /// <summary>
    /// Read-only view of the game's global MediaPlayer, used only to avoid disposing a Song that is
    /// still playing. Never calls Play/Stop/Pause/Resume.
    /// </summary>
    public interface ISongPlayback
    {
        bool IsActive(object song);
        bool IsPlaying { get; }
    }
}
