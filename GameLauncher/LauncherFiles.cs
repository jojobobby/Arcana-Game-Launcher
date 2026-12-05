using System;
using System.IO;

namespace GameLauncher
{
    /// <summary>Moving and deleting what may be a file (an exe) or a folder (a macOS app bundle).</summary>
    internal static class LauncherFiles
    {
        public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

        public static void Move(string from, string to)
        {
            if (Directory.Exists(from)) Directory.Move(from, to);
            else File.Move(from, to);
        }

        /// <summary>Deletes a file or a folder if it is there. A failure is logged and left for the next start.</summary>
        public static void DeletePath(string path)
        {
            try
            {
                if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
                else if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Warn($"Could not delete {path}.", ex);
            }
        }
    }
}
