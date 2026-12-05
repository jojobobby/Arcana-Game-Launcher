using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace GameLauncher.Platform.Unix
{
    /// <summary>
    /// macOS: Arcana-mac.tar.gz from /client/mac holding Arcana.app (universal, ad-hoc signed). The launcher runs the
    /// bundle's binary, Arcana.app/Contents/MacOS/Arcana, itself rather than through `open`, so the process it starts is
    /// the game and can be found again; the working directory is the game folder (a GUI start would give it "/", which is
    /// read-only, and the client writes its perf log beside its working directory). Files the launcher writes carry no
    /// quarantine flag (its Info.plist does not set LSFileQuarantineEnabled), so the game starts without a Gatekeeper prompt.
    /// </summary>
    internal sealed class MacGameFormat : IGameClientFormat
    {
        public const string BundleExtension = ".app";

        public string Route => "/client/mac";
        public string PackageExtension => ".tar.gz";

        public bool IsAcceptableExecutable(string executable) =>
            GameFileNames.IsPlainName(executable) && executable.Length > BundleExtension.Length &&
            executable.EndsWith(BundleExtension, StringComparison.OrdinalIgnoreCase);

        /// <summary>"Arcana.app" runs "Arcana.app/Contents/MacOS/Arcana" (a bundle's binary carries the bundle's name).</summary>
        public string LaunchFile(string executable) =>
            executable + "/Contents/MacOS/" + executable.Substring(0, executable.Length - BundleExtension.Length);

        public void Unpack(string package, string folder) => TarGzPackage.Unpack(package, folder);

        public ProcessStartInfo StartInfo(string launchFile, string gameFolder) =>
            new ProcessStartInfo(launchFile) { WorkingDirectory = gameFolder, UseShellExecute = false };

        // macOS lets a running app's folder be renamed, so this check is all that keeps an update from swapping it out.
        public bool AnyRunningFrom(string folder) => GameProcesses.AnyRunningFrom(folder, "Arcana", ImagePath);

        [DllImport("libproc", SetLastError = true)]
        private static extern int proc_pidpath(int pid, byte[] buffer, uint size);

        /// <summary>The process's executable from proc_pidpath; null when it is gone or not this user's.</summary>
        public static string ImagePath(int processId)
        {
            var buffer = new byte[4096];
            var length = proc_pidpath(processId, buffer, (uint)buffer.Length);
            return length > 0 ? Encoding.UTF8.GetString(buffer, 0, length) : null;
        }
    }
}
