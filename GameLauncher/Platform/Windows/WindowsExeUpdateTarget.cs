namespace GameLauncher.Platform.Windows
{
    /// <summary>
    /// Windows, as since 1.0.10: ArcanaLauncher.exe from the release's top-level fields, downloaded straight to
    /// "ArcanaLauncher.exe.new" beside the running exe, which Windows lets the swap rename. A folder that refuses the
    /// rename fails the swap, which is logged and leaves this version running.
    /// </summary>
    internal sealed class WindowsExeUpdateTarget : ILauncherUpdateTarget
    {
        private readonly string _exe;

        public WindowsExeUpdateTarget(string exe)
        {
            _exe = exe;
        }

        public string AssetKey => null;
        public string IdentityFile => _exe;
        public string InstallPath => _exe;
        public string Executable => _exe;
        public string WhyNotWritable() => null;
        public string DownloadPath(LauncherRelease release) => _exe + ".new";
        public string Stage(string download) => download;
    }
}
