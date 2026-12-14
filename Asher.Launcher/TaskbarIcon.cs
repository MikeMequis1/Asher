using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Asher.SDK.Logging;

namespace Asher.Launcher
{
    /// <summary>
    /// Windows-only taskbar identity for the in-process game.
    ///
    /// The launcher hosts the game in its own process, so the taskbar would show the launcher's
    /// identity and default icon. This helper (1) assigns an explicit AppUserModelID derived from
    /// the real game executable and (2) replaces the main window icons with the icon embedded in
    /// <c>DustAET.real.exe</c>. Nothing is written to the game files; the icon is extracted at run time.
    /// </summary>
    internal static class TaskbarIcon
    {
        private const uint WmSetIcon = 0x0080;
        private const int IconSmall = 0;
        private const int IconBig = 1;
        private const int PollIntervalMs = 100;
        private const int PollAttempts = 1200; // two minutes: the game may take a while on slow disks

        // Kept alive for the lifetime of the window. The process exit releases them.
        private static IntPtr _smallIcon;
        private static IntPtr _bigIcon;

        /// <summary>
        /// Applies the identity and starts the icon watcher. Never throws: a taskbar cosmetic must
        /// not prevent the game from starting.
        /// </summary>
        public static void Apply(string gameExecutablePath)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(gameExecutablePath) || !File.Exists(gameExecutablePath))
                    return;

                ApplyAppUserModelId(gameExecutablePath);
                StartIconWatcher(gameExecutablePath);
            }
            catch (Exception ex)
            {
                TryLog("Taskbar identity skipped: " + ex.Message);
            }
        }

        private static void ApplyAppUserModelId(string gameExecutablePath)
        {
            try
            {
                var appId = BuildAppUserModelId(gameExecutablePath);
                var result = SetCurrentProcessExplicitAppUserModelID(appId);
                if (result != 0)
                    TryLog($"SetCurrentProcessExplicitAppUserModelID failed (0x{result:X8}).");
            }
            catch (Exception ex)
            {
                TryLog("AppUserModelID not applied: " + ex.Message);
            }
        }

        private static void StartIconWatcher(string gameExecutablePath)
        {
            var thread = new Thread(() => WatchForMainWindow(gameExecutablePath))
            {
                IsBackground = true,
                Name = "Asher taskbar icon"
            };
            thread.Start();
        }

        private static void WatchForMainWindow(string gameExecutablePath)
        {
            try
            {
                using (var process = Process.GetCurrentProcess())
                {
                    for (var attempt = 0; attempt < PollAttempts; attempt++)
                    {
                        process.Refresh();
                        var handle = process.MainWindowHandle;
                        if (handle != IntPtr.Zero && ApplyIcon(handle, gameExecutablePath))
                            return;

                        Thread.Sleep(PollIntervalMs);
                    }
                }
            }
            catch (Exception ex)
            {
                TryLog("Game window icon not applied: " + ex.Message);
            }
        }

        private static bool ApplyIcon(IntPtr windowHandle, string gameExecutablePath)
        {
            try
            {
                if (ExtractIconEx(gameExecutablePath, 0, out var large, out var small, 1) == 0)
                    return false;

                if (large == IntPtr.Zero && small == IntPtr.Zero)
                    return false;

                if (large != IntPtr.Zero)
                    SendMessage(windowHandle, WmSetIcon, (IntPtr)IconBig, large);

                if (small != IntPtr.Zero)
                    SendMessage(windowHandle, WmSetIcon, (IntPtr)IconSmall, small);

                _bigIcon = large;
                _smallIcon = small;
                return true;
            }
            catch (Exception ex)
            {
                TryLog("Could not set the game window icon: " + ex.Message);
                return false;
            }
        }

        private static void TryLog(string message)
        {
            try
            {
                AsherLog.Warning("[taskbar] " + message);
            }
            catch
            {
                // Logging must never break startup.
            }
        }

        /// <summary>
        /// Explicit AppUserModelID derived from the real game executable: stable across runs,
        /// distinct per installation, and different from the launcher's implicit identity.
        /// </summary>
        private static string BuildAppUserModelId(string gameExecutablePath)
        {
            var normalized = NormalizePath(gameExecutablePath);

            // FNV-1a (64-bit): deterministic, dependency-free and stable across runs.
            ulong hash = 14695981039346656037UL;
            foreach (var character in normalized)
            {
                hash ^= character;
                hash *= 1099511628211UL;
            }

            return "Asher.Dust." + hash.ToString("x16");
        }

        private static string NormalizePath(string path)
        {
            var full = Path.GetFullPath(path).Replace('/', '\\');
            return full.TrimEnd('\\').ToLowerInvariant();
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern uint ExtractIconEx(
            string fileName,
            int iconIndex,
            out IntPtr largeIcon,
            out IntPtr smallIcon,
            uint iconCount);

        [DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr windowHandle, uint message, IntPtr wParam, IntPtr lParam);
    }
}
