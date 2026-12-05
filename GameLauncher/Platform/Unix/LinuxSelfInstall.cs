using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GameLauncher.Platform.Unix
{
    /// <summary>
    /// Linux: the launcher is one file, so installing is copying it into its data folder and adding the applications menu
    /// entry and icon the desktop looks for:
    ///   $XDG_DATA_HOME/Arcana Launcher/ArcanaLauncher                        the launcher (0755)
    ///   $XDG_DATA_HOME/applications/arcana-launcher.desktop                  the menu entry
    ///   $XDG_DATA_HOME/icons/hicolor/256x256/apps/arcana-launcher.png        its icon
    /// ($XDG_DATA_HOME is ~/.local/share unless set.) The game already lives in that data folder wherever the launcher
    /// runs from, so nothing moves. A local build uses its own folder and "arcana-launcher-local" names.
    /// </summary>
    internal sealed class LinuxSelfInstall : ISelfInstall
    {
        public const string BinaryName = LinuxBinaryUpdateTarget.BinaryName;
        public const string IconResource = "ArcanaLauncher.png";

        private readonly LauncherPaths _paths;
        private readonly string _dataHome;
        private readonly string _entryName;
        private readonly string _running;

        /// <param name="dataHome">$XDG_DATA_HOME (the folder holding the data folder, applications and icons).</param>
        /// <param name="running">The running launcher's executable.</param>
        public LinuxSelfInstall(LauncherPaths paths, string dataHome, string running, bool releaseBuild)
        {
            _paths = paths;
            _dataHome = dataHome;
            _running = running;
            _entryName = releaseBuild ? "arcana-launcher" : "arcana-launcher-local";
        }

        public string InstalledPath => Path.Combine(_paths.DataDir, BinaryName);
        public string DesktopEntryPath => Path.Combine(_dataHome, "applications", _entryName + ".desktop");
        public string IconPath => Path.Combine(_dataHome, "icons", "hicolor", "256x256", "apps", _entryName + ".png");

        public bool CanInstallItself => true;

        public string InstalledExecutable() => File.Exists(InstalledPath) ? InstalledPath : null;

        public bool RunsFromInstall() =>
            _running != null && LauncherInfo.SameFolder(Path.GetDirectoryName(_running), _paths.DataDir) &&
            Path.GetFileName(_running) == BinaryName;

        public async Task<StartRequest> InstallAsync(LauncherSelfUpdate updates, IReadOnlyList<string> launcherArguments,
            IProgress<double> progress, CancellationToken cancel)
        {
            if (_running == null || !File.Exists(_running))
                throw new LauncherException("Install failed", "Arcana Launcher could not find its own file to copy.");
            try
            {
                await Task.Run(Install, cancel).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new LauncherException("Install failed", $"Couldn't install Arcana Launcher into {_paths.DataDir}: {ex.Message}", ex);
            }
            progress?.Report(100);
            // --adopt names the old copy's folder: the installed launcher says it can be deleted (nothing moves on Linux).
            var arguments = launcherArguments.Concat(new[] { "--adopt", Path.GetDirectoryName(_running) }).ToArray();
            return new StartRequest(InstalledPath, arguments);
        }

        private void Install()
        {
            Directory.CreateDirectory(_paths.DataDir);
            var staged = InstalledPath + ".new";
            File.Copy(_running, staged, overwrite: true);
            UnixFiles.SetMode(staged, UnixFiles.Executable);
            File.Move(staged, InstalledPath, overwrite: true);
            Log.Info($"Copied the launcher to {InstalledPath}.");

            Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
            using (var icon = typeof(LinuxSelfInstall).Assembly.GetManifestResourceStream(IconResource))
            {
                if (icon == null) throw new InvalidOperationException($"The launcher was built without its {IconResource} resource.");
                using (var file = File.Create(IconPath))
                    icon.CopyTo(file);
            }

            Directory.CreateDirectory(Path.GetDirectoryName(DesktopEntryPath));
            var entry = DesktopEntryPath + ".new";
            File.WriteAllText(entry, DesktopEntry(InstalledPath, _entryName,
                LauncherInfo.IsReleaseBuild ? LauncherInfo.Name : LauncherInfo.Name + " (local build)"), new UTF8Encoding(false));
            File.Move(entry, DesktopEntryPath, overwrite: true);
            Log.Info($"Added the applications menu entry {DesktopEntryPath} and icon {IconPath}.");
        }

        /// <summary>The menu entry (freedesktop.org Desktop Entry 1.5). The icon is named, so the icon theme finds it.</summary>
        public static string DesktopEntry(string executable, string iconName, string name) =>
            "[Desktop Entry]\n" +
            "Type=Application\n" +
            "Version=1.5\n" +
            "Name=" + name + "\n" +
            "Comment=Install, update and play Arcana\n" +
            "Exec=" + ExecQuote(executable) + "\n" +
            "Icon=" + iconName + "\n" +
            "Terminal=false\n" +
            "Categories=Game;\n" +
            "StartupWMClass=ArcanaLauncher\n";

        /// <summary>
        /// <paramref name="path"/> as one Exec argument: in double quotes, with ", `, $ and \ escaped by a backslash and %
        /// doubled (the Exec rules), then every backslash doubled again (the rules for any string value).
        /// </summary>
        public static string ExecQuote(string path)
        {
            if (path.IndexOfAny(new[] { '\n', '\r' }) >= 0)
                throw new ArgumentException("A path with a line break cannot go in a desktop entry.", nameof(path));
            var quoted = new StringBuilder("\"");
            foreach (var c in path)
            {
                if (c == '"' || c == '`' || c == '$' || c == '\\') quoted.Append('\\');
                if (c == '%') quoted.Append('%');
                quoted.Append(c);
            }
            return quoted.Append('"').ToString().Replace("\\", "\\\\");
        }

        public MoveHint MoveHint() => null;

        public void RecordInstalledVersion()
        {
        }
    }
}
