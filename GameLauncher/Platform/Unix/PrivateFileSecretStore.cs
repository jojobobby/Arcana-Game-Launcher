using System.IO;
using System.Runtime.Versioning;

namespace GameLauncher.Platform.Unix
{
    /// <summary>
    /// macOS and Linux: the access code sits in settings.json as typed, and settings.json is created readable and writable
    /// by this user only (0600), the way ssh keys and git credentials are kept. Each save makes a new file with that mode,
    /// so a file someone opened up is closed again on the next save.
    /// </summary>
    [UnsupportedOSPlatform("windows")]
    internal sealed class PrivateFileSecretStore : ISecretStore
    {
        public const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        public string Protect(string code) => code;

        public string Unprotect(string stored) => string.IsNullOrWhiteSpace(stored) ? null : stored;

        public FileStream CreateSettingsFile(string path)
        {
            // A leftover temp file keeps its old mode on open: start from nothing.
            File.Delete(path);
            return new FileStream(path, new FileStreamOptions
            {
                Mode = System.IO.FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                UnixCreateMode = FileMode,
            });
        }
    }
}
