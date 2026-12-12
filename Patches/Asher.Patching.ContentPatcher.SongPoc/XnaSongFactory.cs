using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Asher.ContentPatcher.SongPoc;
using Microsoft.Xna.Framework.Media;

namespace Asher.Patching.ContentPatcher.SongPoc
{
    /// <summary>
    /// Uses the same internal Song constructor as XNA's SongReader. Song.FromUri is not used: the
    /// harness proved it rejects paths containing spaces and leaves Song.Duration at zero.
    /// </summary>
    internal sealed class XnaSongFactory : ISongFactory
    {
        private readonly TimeSpan _duration;

        public XnaSongFactory(TimeSpan duration)
        {
            _duration = duration > TimeSpan.Zero
                ? duration
                : TimeSpan.FromSeconds(62);
        }

        public ISongHandle Create(string path)
        {
            var fullPath = Path.GetFullPath(path);
            if (!SongAudioSignature.IsSupported(fullPath))
            {
                throw new InvalidOperationException(
                    "unsupported or invalid audio file: " + fullPath);
            }

            var song = CreateWithSongReaderConstructor(
                fullPath,
                (int)Math.Max(1, _duration.TotalMilliseconds));

            try
            {
                return new XnaSongHandle(song, _duration);
            }
            catch
            {
                song.Dispose();
                throw;
            }
        }

        private static Song CreateWithSongReaderConstructor(string path, int durationMilliseconds)
        {
            var ctor = typeof(Song).GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { typeof(string), typeof(string), typeof(int) },
                null);

            if (ctor == null)
            {
                throw new MissingMethodException(
                    "Song(string,string,int) was not found; the XNA version is not supported by this PoC");
            }

            try
            {
                return (Song)ctor.Invoke(new object[]
                {
                    Path.GetFileNameWithoutExtension(path),
                    path,
                    durationMilliseconds
                });
            }
            catch (TargetInvocationException ex) when (ex.InnerException != null)
            {
                throw new InvalidOperationException(
                    "Song load failed: " + ex.InnerException.Message,
                    ex.InnerException);
            }
        }
    }

    internal sealed class XnaSongHandle : ISongHandle
    {
        private readonly Song _song;
        private int _disposed;

        public XnaSongHandle(Song song, TimeSpan fallbackDuration)
        {
            _song = song ?? throw new ArgumentNullException(nameof(song));
            Metadata = XnaSongMetadata.From(song, fallbackDuration);
        }

        public object Value => _song;
        public ISongMetadata Metadata { get; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
                _song.Dispose();
        }
    }
}
