using System;
using System.IO;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace GameLauncher.Platform.Windows
{
    /// <summary>
    /// The access code encrypted for this Windows user (DPAPI, with the entropy every Windows launcher since 1.0.12 uses),
    /// so a settings.json copied to another PC or account opens nothing, and the file today's release wrote still reads.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class DpapiSecretStore : ISecretStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("TidanGames.ArcanaLauncher.AccessCode");

        public string Protect(string code)
        {
            if (code == null) return null;
            try
            {
                return Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(code), Entropy, DataProtectionScope.CurrentUser));
            }
            catch (CryptographicException ex)
            {
                // Not fatal: the code still works for this run and is asked for again next time.
                Log.Warn("Could not encrypt the access code; it will not be remembered.", ex);
                return null;
            }
        }

        public string Unprotect(string stored)
        {
            if (string.IsNullOrWhiteSpace(stored)) return null;
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), Entropy, DataProtectionScope.CurrentUser));
            }
            catch (Exception ex) when (ex is CryptographicException || ex is FormatException)
            {
                Log.Info("The saved access code is not readable for this Windows user; it will be asked for again.");
                return null;
            }
        }

        // %LocalAppData% is already this user's alone.
        public FileStream CreateSettingsFile(string path) => new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
    }
}
