using System;
using System.IO;
using System.Reflection;
using Microsoft.Xna.Framework.Media;

namespace Asher.Patching.ContentPatcher.V2
{
    /// <summary>
    /// Uses the same internal Song constructor as XNA's SongReader, exactly as validated by the Song
    /// PoC. Song.FromUri is not used: it rejects paths containing spaces and leaves Duration at zero.
    /// </summary>
    internal sealed class XnaSongAssetFactory : ISongAssetFactory
    {
        public object Create(string path, TimeSpan duration)
        {
            var fullPath = Path.GetFullPath(path);
            var durationMilliseconds = (int)Math.Max(1, duration.TotalMilliseconds);

            var ctor = typeof(Song).GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { typeof(string), typeof(string), typeof(int) },
                null);

            if (ctor == null)
            {
                throw new MissingMethodException(
                    "Song(string,string,int) was not found; this XNA version is not supported");
            }

            try
            {
                return ctor.Invoke(new object[]
                {
                    Path.GetFileNameWithoutExtension(fullPath),
                    fullPath,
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
}
