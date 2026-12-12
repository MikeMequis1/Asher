using HarmonyLib;
using System;
using System.Reflection;

namespace Asher.Patching.Audio
{
    public static class HarmonyMusicHook
    {
        public static void Apply(Harmony harmony, string moduleDirectory)
        {
            var runtime = AudioRuntime.Instance;
            runtime.Initialize(moduleDirectory);

            if (runtime.PlayMethod == null)
            {
                AudioLog.Write("harmony", null, "play_hook_missing", "original audio remains active");
                return;
            }

            try
            {
                MethodInfo prefix = typeof(HarmonyMusicHook).GetMethod(
                    "PrefixPlay", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                harmony.Patch(runtime.PlayMethod, prefix: new HarmonyMethod(prefix));
                AudioLog.Write("harmony", null, "play_hook_installed", "Dust.Audio.Music.Play(string)");
            }
            catch (Exception ex)
            {
                AudioLog.Write("harmony", null, "play_hook_failed", ex.GetType().Name + ": " + ex.Message);
            }

            if (runtime.VolumeMethod != null)
            {
                try
                {
                    MethodInfo prefix = typeof(HarmonyMusicHook).GetMethod(
                        "PrefixVolume", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                    harmony.Patch(runtime.VolumeMethod, prefix: new HarmonyMethod(prefix));
                    AudioLog.Write("harmony", null, "volume_hook_installed", "Dust.Audio.Sound.SetMusicVolume(float)");
                }
                catch (Exception ex)
                {
                    AudioLog.Write("harmony", null, "volume_hook_failed", ex.GetType().Name + ": " + ex.Message);
                }
            }
        }

        private static bool PrefixPlay(string __0)
        {
            try
            {
                string reason;
                return !AudioRuntime.Instance.ShouldSuppressOriginal(__0, out reason);
            }
            catch (Exception ex)
            {
                AudioRuntime.Instance.ReportHookFailure("play", ex);
                return true;
            }
        }

        private static bool PrefixVolume(float __0)
        {
            try
            {
                return !AudioRuntime.Instance.HandleSetMusicVolume(__0);
            }
            catch (Exception ex)
            {
                AudioRuntime.Instance.ReportHookFailure("volume", ex);
                return true;
            }
        }
    }
}
