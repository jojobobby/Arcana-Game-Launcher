using System;
using System.IO;
using System.Linq;

namespace GameLauncher.Platform.Unix
{
    /// <summary>Unix file modes and volumes. Modes do nothing on Windows, where the tests also unpack Unix packages.</summary>
    internal static class UnixFiles
    {
        public const UnixFileMode Executable =
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
            UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

        public static void SetMode(string path, UnixFileMode mode)
        {
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(path, mode);
        }

        /// <summary>
        /// The mount point holding <paramref name="path"/> (the longest one it lies under), so two folders on one volume
        /// share one free-space check. "/" when the mounts cannot be listed.
        /// </summary>
        public static string VolumeOf(string path)
        {
            var full = Path.GetFullPath(path);
            try
            {
                return DriveInfo.GetDrives()
                    .Select(d => d.RootDirectory.FullName)
                    .Where(mount => full == mount.TrimEnd('/') || full.StartsWith(mount.EndsWith('/') ? mount : mount + "/", StringComparison.Ordinal))
                    .OrderByDescending(mount => mount.Length)
                    .FirstOrDefault() ?? "/";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Warn("Could not list the mounted volumes; checking free space on /.", ex);
                return "/";
            }
        }
    }
}
