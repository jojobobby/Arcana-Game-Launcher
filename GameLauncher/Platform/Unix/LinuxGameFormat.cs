using System;
using System.Diagnostics;
using System.IO;

namespace GameLauncher.Platform.Unix
{
    /// <summary>
    /// Linux: Arcana-linux.tar.gz from /client/linux, files at the root with their modes (Arcana is 0755), and the
    /// launcher runs &lt;game folder&gt;/Arcana itself with the game folder as working directory.
    /// </summary>
    internal sealed class LinuxGameFormat : IGameClientFormat
    {
        public const string GameProcessName = "Arcana";

        public string Route => "/client/linux";
        public string PackageExtension => ".tar.gz";

        public bool IsAcceptableExecutable(string executable) =>
            GameFileNames.IsPlainName(executable) && !executable.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);

        public string LaunchFile(string executable) => executable;

        public void Unpack(string package, string folder) => TarGzPackage.Unpack(package, folder);

        public ProcessStartInfo StartInfo(string launchFile, string gameFolder) =>
            new ProcessStartInfo(launchFile) { WorkingDirectory = gameFolder, UseShellExecute = false };

        // Linux lets a running game's folder be renamed, so this check is all that keeps an update from swapping it out.
        public bool AnyRunningFrom(string folder) => GameProcesses.AnyRunningFrom(folder, GameProcessName, ImagePath);

        /// <summary>The process's executable from /proc/&lt;pid&gt;/exe; " (deleted)" when it was replaced since it started.</summary>
        public static string ImagePath(int processId) =>
            new FileInfo("/proc/" + processId + "/exe").LinkTarget;
    }
}
