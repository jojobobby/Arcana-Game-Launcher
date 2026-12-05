using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace GameLauncher.Platform.Windows
{
    /// <summary>
    /// Windows: Arcana-client.zip from /client, files at the root, Arcana.exe started through the shell, exactly as every
    /// Windows launcher has done it.
    /// </summary>
    internal sealed class WindowsGameFormat : IGameClientFormat
    {
        public const string GameProcessName = "Arcana";
        private const uint ProcessQueryLimitedInformation = 0x1000;

        public string Route => "/client";
        public string PackageExtension => ".zip";

        public bool IsAcceptableExecutable(string executable) =>
            GameFileNames.IsPlainName(executable) && executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

        public string LaunchFile(string executable) => executable;

        // ExtractToDirectory refuses entries that would land outside the target folder.
        public void Unpack(string package, string folder) => ZipFile.ExtractToDirectory(package, folder);

        public ProcessStartInfo StartInfo(string launchFile, string gameFolder) =>
            new ProcessStartInfo(launchFile) { WorkingDirectory = gameFolder, UseShellExecute = true };

        // A running Arcana.exe also locks its folder, so the install swap would fail rather than break it.
        [SupportedOSPlatform("windows")]
        public bool AnyRunningFrom(string folder) => GameProcesses.AnyRunningFrom(folder, GameProcessName, ImagePath);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inherit, int processId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        /// <summary>
        /// The process's exe path from QueryFullProcessImageName, which needs only limited query rights, so it also works
        /// for a game started elevated. Null when the process is gone.
        /// </summary>
        [SupportedOSPlatform("windows")]
        public static string ImagePath(int processId)
        {
            var handle = OpenProcess(ProcessQueryLimitedInformation, false, processId);
            if (handle == IntPtr.Zero) return null;
            try
            {
                var size = 1024;
                var name = new StringBuilder(size);
                return QueryFullProcessImageName(handle, 0, name, ref size) ? name.ToString(0, size) : null;
            }
            finally
            {
                CloseHandle(handle);
            }
        }
    }
}
