using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace GameLauncher.Platform
{
    /// <summary>
    /// Is the game running from a folder? Processes are found by name, then kept only when their executable lies inside
    /// the folder: a game from the other channel's folder, or anything else called Arcana, does not count. How a
    /// process's executable path is read is the platform's part (<c>imagePath</c>).
    /// </summary>
    internal static class GameProcesses
    {
        public static bool AnyRunningFrom(string folder, string processName, Func<int, string> imagePath)
        {
            if (string.IsNullOrEmpty(folder)) return false;
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar;
            foreach (var process in Process.GetProcessesByName(processName))
            {
                using (process)
                {
                    string path;
                    try
                    {
                        path = imagePath(process.Id);
                    }
                    catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is Win32Exception)
                    {
                        // Another user's process, or one that just ended.
                        continue;
                    }
                    if (path != null && path.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }
    }
}
