using System;

namespace Asher.SDK
{
    /// <summary>
    /// Process-wide game root resolved by the runtime context. Mods read configs/assets relative
    /// to this path so staging uses its working copy instead of the original installation.
    /// </summary>
    public static class AsherEnvironment
    {
        private static string _gamePath = AppDomain.CurrentDomain.BaseDirectory;

        public static string GamePath
        {
            get { return _gamePath; }
            set
            {
                _gamePath = string.IsNullOrWhiteSpace(value)
                    ? AppDomain.CurrentDomain.BaseDirectory
                    : value;
            }
        }
    }
}
