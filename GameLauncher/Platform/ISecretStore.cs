using System.IO;

namespace GameLauncher.Platform
{
    /// <summary>
    /// How settings.json keeps the development access code on this platform (Strategy). Windows encrypts it for the
    /// Windows user (DPAPI); macOS and Linux keep it in a settings file only the user can read (mode 0600).
    /// </summary>
    internal interface ISecretStore
    {
        /// <summary>What settings.json holds for <paramref name="code"/> (already cleaned); null when it cannot be kept.</summary>
        string Protect(string code);

        /// <summary>The code behind a settings.json value, or null when it is missing, damaged or another user's.</summary>
        string Unprotect(string stored);

        /// <summary>Creates (or replaces) the file settings.json is written to first.</summary>
        FileStream CreateSettingsFile(string path);
    }
}
