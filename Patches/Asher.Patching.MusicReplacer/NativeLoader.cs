using System;
using System.IO;
using System.Runtime.InteropServices;

namespace Asher.Patching.MusicReplacer
{
    /// <summary>Loads FAudio.dll from the mod payload by absolute path (no PATH dependency).</summary>
    public static class NativeLoader
    {
        [DllImport("kernel32", CharSet = CharSet.Ansi, SetLastError = true)]
        private static extern IntPtr LoadLibrary(string fileName);

        [DllImport("kernel32", CharSet = CharSet.Ansi)]
        private static extern IntPtr GetModuleHandle(string moduleName);

        public static bool Ensure(string path, out string error)
        {
            error = null;
            try
            {
                if (GetModuleHandle("FAudio.dll") != IntPtr.Zero)
                    return true;
                if (!File.Exists(path))
                {
                    error = "FAudio.dll not found at " + path;
                    return false;
                }
                IntPtr handle = LoadLibrary(path);
                if (handle == IntPtr.Zero)
                {
                    error = "LoadLibrary failed for " + path + " error=" + Marshal.GetLastWin32Error();
                    return false;
                }
                return true;
            }
            catch (Exception ex)
            {
                error = ex.GetType().Name + ": " + ex.Message;
                return false;
            }
        }
    }
}


