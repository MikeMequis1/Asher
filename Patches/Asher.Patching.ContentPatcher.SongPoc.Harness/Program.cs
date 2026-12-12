using System;
using System.IO;
using System.Reflection;
using System.Threading;
using Asher.ContentPatcher.SongPoc;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Content;
using Microsoft.Xna.Framework.Media;

namespace Asher.Patching.ContentPatcher.SongPoc.Harness
{
    internal static class Program
    {
        private static int Main(string[] args)
        {
            if (args.Length == 0)
            {
                Console.WriteLine("usage: <harness> [--factory|--internal|--content-manager|--content-manager-fallback] <audio-file>");
                return 2;
            }

            var factoryMode = string.Equals(args[0], "--factory", StringComparison.OrdinalIgnoreCase);
            var internalCtor = string.Equals(args[0], "--internal", StringComparison.OrdinalIgnoreCase);
            var contentManagerMode = string.Equals(args[0], "--content-manager", StringComparison.OrdinalIgnoreCase);
            var contentManagerFallbackMode = string.Equals(args[0], "--content-manager-fallback", StringComparison.OrdinalIgnoreCase);
            var pathArg = (factoryMode || internalCtor || contentManagerMode || contentManagerFallbackMode)
                          && args.Length > 1
                ? args[1]
                : args[0];
            var path = Path.GetFullPath(pathArg);
            if (!File.Exists(path))
            {
                Console.WriteLine("file_missing=" + path);
                return 2;
            }

            if (contentManagerMode)
                return RunContentManagerCheck(path, fallback: false);

            if (contentManagerFallbackMode)
                return RunContentManagerCheck(path, fallback: true);

            Song? song = null;
            ISongHandle? handle = null;
            try
            {
                if (factoryMode)
                {
                    var factory = new XnaSongFactory(TimeSpan.FromSeconds(62));
                    handle = factory.Create(path);
                    song = handle.Value as Song;
                    if (song == null)
                        throw new InvalidOperationException("factory did not return a Song");

                    Console.WriteLine("song_loaded=ok mode=factory");
                    Console.WriteLine("factory_metadata_name=" + handle.Metadata.Name);
                    Console.WriteLine("factory_metadata_duration=" + handle.Metadata.Duration);
                }
                else
                {
                    song = internalCtor
                        ? LoadWithInternalCtor(path, 62000)
                        : Song.FromUri(
                            Path.GetFileNameWithoutExtension(path),
                            new Uri(path, UriKind.Absolute));

                    Console.WriteLine("song_loaded=ok mode=" + (internalCtor ? "internal-ctor" : "from-uri"));
                }

                Console.WriteLine("song_name=" + song.Name);
                Console.WriteLine("song_duration=" + song.Duration);
                Console.WriteLine("song_is_disposed=" + song.IsDisposed);
            }
            catch (Exception ex)
            {
                Console.WriteLine("song_load_failed=" + ex.GetType().Name + ": " + ex.Message);
                Console.WriteLine(ex);
                try { handle?.Dispose(); } catch { }
                return 1;
            }

            try
            {
                FrameworkDispatcher.Update();
                MediaPlayer.Volume = 0f;
                MediaPlayer.Play(song);
                Console.WriteLine("mediaplayer_play=ok state=" + MediaPlayer.State);
                Console.WriteLine("song_duration_after_play=" + song.Duration);
                Console.WriteLine(
                    "mediaplayer_active_song=" +
                    (MediaPlayer.Queue.ActiveSong == null
                        ? "<null>"
                        : MediaPlayer.Queue.ActiveSong.Name));

                Pump(500);
                Console.WriteLine("mediaplayer_state_after_wait=" + MediaPlayer.State);
                Console.WriteLine("song_duration_after_wait=" + song.Duration);

                MediaPlayer.Pause();
                Console.WriteLine("mediaplayer_state_after_pause=" + MediaPlayer.State);
                MediaPlayer.Resume();
                Console.WriteLine("mediaplayer_state_after_resume=" + MediaPlayer.State);
                MediaPlayer.Stop();
                Console.WriteLine("mediaplayer_state_after_stop=" + MediaPlayer.State);
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    "mediaplayer_failed=" + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                try { MediaPlayer.Stop(); } catch { }
                if (handle != null)
                {
                    try { handle.Dispose(); } catch { }
                }
                else
                {
                    try { song?.Dispose(); } catch { }
                }
            }

            return 0;
        }

        private static int RunContentManagerCheck(string sourcePath, bool fallback)
        {
            var root = Path.Combine(
                Path.GetTempPath(),
                "asher-song-poc-content-" + Guid.NewGuid().ToString("N"));
            var patches = Path.Combine(root, "patches");
            var assets = Path.Combine(patches, "assets");
            var originalDir = Path.Combine(root, "voice", "Narration");
            Directory.CreateDirectory(assets);
            Directory.CreateDirectory(originalDir);

            var originalXnb = Path.ChangeExtension(sourcePath, ".xnb");
            if (!File.Exists(originalXnb))
            {
                Console.WriteLine("content_manager_original_xnb_missing=" + originalXnb);
                return 1;
            }

            File.Copy(originalXnb, Path.Combine(originalDir, "narration_000.xnb"), true);
            File.Copy(sourcePath, Path.Combine(originalDir, "narration_000.wma"), true);

            var customPath = Path.Combine(assets, "narration_000.wma");
            if (fallback)
                File.WriteAllBytes(customPath, new byte[] { 1, 2, 3, 4, 5 });
            else
                File.Copy(sourcePath, customPath, true);

            try
            {
                var entry = new SongReplacementEntry(
                    "voice/Narration/narration_000",
                    "Song",
                    "assets/narration_000.wma");

                if (!SongReplacementPlanner.TryCreate(patches, entry, out var plan, out var error))
                {
                    Console.WriteLine("content_manager_plan_failed=" + error);
                    return 1;
                }

                var options = new SongPocOptions(
                    plan!,
                    new XnaSongFactory(TimeSpan.FromSeconds(62)),
                    new XnaSongPlayback(),
                    Console.WriteLine,
                    Console.WriteLine);

                var original = new ContentManager(new FakeServiceProvider(), root);
                var wrapped = SongPocContentManager.CreateFrom(original, options);
                if (wrapped == null)
                {
                    Console.WriteLine("content_manager_wrap_failed");
                    return 1;
                }

                if (fallback)
                {
                    var loaded = wrapped.Load<Song>("voice/Narration/narration_000");
                    if (loaded == null || loaded.Duration <= TimeSpan.Zero)
                    {
                        Console.WriteLine("content_manager_fallback_failed");
                        return 1;
                    }

                    Console.WriteLine("content_manager_fallback=ok duration=" + loaded.Duration);
                    wrapped.Unload();
                    if (!loaded.IsDisposed)
                    {
                        Console.WriteLine("content_manager_fallback_dispose_failed");
                        return 1;
                    }

                    Console.WriteLine("content_manager_fallback_dispose=ok");
                    wrapped.Dispose();
                    return 0;
                }

                var first = wrapped.Load<Song>("voice/Narration/narration_000");
                Console.WriteLine("content_manager_target=ok");

                var second = wrapped.Load<Song>("voice/Narration/narration_000");
                if (!ReferenceEquals(first, second))
                {
                    Console.WriteLine("content_manager_cache_failed");
                    return 1;
                }
                Console.WriteLine("content_manager_cache=ok");

                var otherFailed = false;
                try
                {
                    wrapped.Load<Song>("voice/Narration/narration_050");
                }
                catch (ContentLoadException)
                {
                    otherFailed = true;
                }

                if (!otherFailed)
                {
                    Console.WriteLine("content_manager_other_failed");
                    return 1;
                }
                Console.WriteLine("content_manager_other=ok");

                wrapped.Unload();
                if (!first.IsDisposed)
                {
                    Console.WriteLine("content_manager_dispose_failed");
                    return 1;
                }
                Console.WriteLine("content_manager_dispose=ok");

                wrapped.Dispose();
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine("content_manager_failed=" + ex);
                return 1;
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }

        private sealed class FakeServiceProvider : IServiceProvider
        {
            public object? GetService(Type serviceType) => null;
        }

        private static Song LoadWithInternalCtor(string path, int durationMilliseconds)
        {
            var ctor = typeof(Song).GetConstructor(
                BindingFlags.Instance | BindingFlags.NonPublic,
                null,
                new[] { typeof(string), typeof(string), typeof(int) },
                null);

            if (ctor == null)
                throw new MissingMethodException("Song(string,string,int) not found");

            return (Song)ctor.Invoke(new object[]
            {
                Path.GetFileNameWithoutExtension(path),
                path,
                durationMilliseconds
            });
        }

        private static void Pump(int milliseconds)
        {
            var end = Environment.TickCount + milliseconds;
            while (Environment.TickCount < end)
            {
                FrameworkDispatcher.Update();
                Thread.Sleep(10);
            }
        }
    }
}


