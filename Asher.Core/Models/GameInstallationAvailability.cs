namespace Asher.Core.Models
{
    /// <summary>
    /// Derived availability of a registered installation.
    /// </summary>
    public enum GameInstallationAvailability
    {
        /// <summary>Folder exists and contains the game executable.</summary>
        Valid,

        /// <summary>Folder exists and has an Asher marker, but the game executable is gone.</summary>
        Incomplete,

        /// <summary>Registered path no longer exists.</summary>
        Unavailable,

        /// <summary>Folder exists but does not look like a Dust installation.</summary>
        Invalid
    }
}
