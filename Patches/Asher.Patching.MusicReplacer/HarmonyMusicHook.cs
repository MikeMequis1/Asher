using System;
using System.Reflection;
using HarmonyLib;

namespace Asher.Patching.MusicReplacer
{
    public static class HarmonyMusicHook
    {
        public static void Apply(Harmony harmony, string moduleDirectory)
        {
            var runtime = MusicReplacerRuntime.Instance;
            runtime.Initialize(moduleDirectory);

            if (runtime.PlayMethod == null)
            {
                MusicReplacerLog.Write("harmony", null, "play_hook_missing", "original audio remains active");
                return;
            }

            try
            {
                MethodInfo prefix = typeof(HarmonyMusicHook).GetMethod(
                    "PrefixPlay", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                harmony.Patch(runtime.PlayMethod, prefix: new HarmonyMethod(prefix));
                MusicReplacerLog.Write("harmony", null, "play_hook_installed", "Dust.Audio.Music.Play(string)");
            }
            catch (Exception ex)
            {
                MusicReplacerLog.Write("harmony", null, "play_hook_failed", ex.GetType().Name + ": " + ex.Message);
            }

            if (runtime.VolumeMethod != null)
            {
                try
                {
                    MethodInfo prefix = typeof(HarmonyMusicHook).GetMethod(
                        "PrefixVolume", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    harmony.Patch(runtime.VolumeMethod, prefix: new HarmonyMethod(prefix));
                    MusicReplacerLog.Write("harmony", null, "volume_hook_installed", "Dust.Audio.Sound.SetMusicVolume(float)");
                }
                catch (Exception ex)
                {
                    MusicReplacerLog.Write("harmony", null, "volume_hook_failed", ex.GetType().Name + ": " + ex.Message);
                }
            }
        }

        private static bool PrefixPlay(string __0)
        {
            try
            {
                string reason;
                return !MusicReplacerRuntime.Instance.ShouldSuppressOriginal(__0, out reason);
            }
            catch (Exception ex)
            {
                MusicReplacerRuntime.Instance.ReportHookFailure("play", ex);
                return true;
            }
        }

        private static bool PrefixVolume(float __0)
        {
            try
            {
                return !MusicReplacerRuntime.Instance.HandleSetMusicVolume(__0);
            }
            catch (Exception ex)
            {
                MusicReplacerRuntime.Instance.ReportHookFailure("volume", ex);
                return true;
            }
        }
    }
}
