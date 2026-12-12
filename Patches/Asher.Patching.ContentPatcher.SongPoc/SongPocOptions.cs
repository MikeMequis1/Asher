using System;
using Asher.ContentPatcher.SongPoc;

namespace Asher.Patching.ContentPatcher.SongPoc
{
    internal sealed class SongPocOptions
    {
        public SongPocOptions(
            SongReplacementPlan plan,
            ISongFactory factory,
            ISongPlayback playback,
            Action<string> info,
            Action<string> warning)
        {
            Plan = plan ?? throw new ArgumentNullException(nameof(plan));
            Factory = factory ?? throw new ArgumentNullException(nameof(factory));
            Playback = playback ?? throw new ArgumentNullException(nameof(playback));
            Info = info ?? throw new ArgumentNullException(nameof(info));
            Warning = warning ?? throw new ArgumentNullException(nameof(warning));
        }

        public SongReplacementPlan Plan { get; }
        public ISongFactory Factory { get; }
        public ISongPlayback Playback { get; }
        public Action<string> Info { get; }
        public Action<string> Warning { get; }
    }
}
