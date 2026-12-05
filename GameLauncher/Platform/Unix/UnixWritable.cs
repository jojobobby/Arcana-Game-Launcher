using System;
using System.IO;

namespace GameLauncher.Platform.Unix
{
    /// <summary>Whether the launcher may create files in a folder, asked by trying, the only answer the OS stands by.</summary>
    internal static class UnixWritable
    {
        /// <summary>Null when <paramref name="folder"/> takes a new file; otherwise why not.</summary>
        public static string WhyNot(string folder)
        {
            var probe = Path.Combine(folder, ".arcana-launcher-write-check-" + Environment.ProcessId);
            try
            {
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose))
                {
                }
                return null;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                return $"{folder} does not take new files ({ex.GetType().Name}: {ex.Message})";
            }
        }
    }
}
