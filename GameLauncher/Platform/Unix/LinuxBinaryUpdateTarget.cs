using System.IO;

namespace GameLauncher.Platform.Unix
{
    /// <summary>
    /// Linux: the single-file ArcanaLauncher binary. The release's ArcanaLauncher-linux-x64.tar.gz is downloaded to the
    /// cache, its ArcanaLauncher unpacked to "ArcanaLauncher.new" beside the running binary (mode 0755), and swapped in as
    /// a file: Linux lets a running binary be renamed. A folder that takes no new files (a read-only copy) skips the
    /// update before anything is downloaded.
    /// </summary>
    internal sealed class LinuxBinaryUpdateTarget : ILauncherUpdateTarget
    {
        public const string BinaryName = "ArcanaLauncher";

        private readonly string _exe;
        private readonly string _downloadsDir;

        public LinuxBinaryUpdateTarget(string exe, string downloadsDir)
        {
            _exe = exe;
            _downloadsDir = downloadsDir;
        }

        public string AssetKey => "linux-x64";
        public string IdentityFile => _exe;
        public string InstallPath => _exe;
        public string Executable => _exe;

        public string WhyNotWritable() => UnixWritable.WhyNot(Path.GetDirectoryName(_exe));

        public string DownloadPath(LauncherRelease release) => Path.Combine(_downloadsDir, "launcher", release.Sha256 + ".tar.gz");

        public string Stage(string download)
        {
            var unpacked = _exe + ".unpack";
            var staged = _exe + ".new";
            LauncherFiles.DeletePath(unpacked);
            LauncherFiles.DeletePath(staged);
            try
            {
                TarGzPackage.Unpack(download, unpacked);
                var binary = Path.Combine(unpacked, BinaryName);
                if (!File.Exists(binary))
                    throw new InvalidDataException($"The release's package has no {BinaryName}.");
                File.Move(binary, staged);
                UnixFiles.SetMode(staged, UnixFiles.Executable);
                return staged;
            }
            finally
            {
                LauncherFiles.DeletePath(unpacked);
            }
        }
    }
}
