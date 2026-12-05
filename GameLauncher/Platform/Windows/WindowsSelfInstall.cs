using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace GameLauncher.Platform.Windows
{
    /// <summary>
    /// Windows, unchanged: the Inno Setup installer (installer/ArcanaLauncher.iss) puts the launcher in
    /// %LocalAppData%\Programs\Arcana Launcher and records it under its uninstall key. A copy run from elsewhere downloads
    /// the installer from the latest release and runs it with /SILENT /ADOPT="&lt;its folder&gt;", so the installed
    /// launcher moves that folder's game in.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class WindowsSelfInstall : ISelfInstall
    {
        /// <summary>The Inno Setup AppId. Never change it: Windows finds the existing install (and its uninstaller) by it.</summary>
        public const string InnoAppId = "{D5E69C41-93F1-499D-8514-ABD3329B6CC2}";
        public const string UninstallKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + InnoAppId + "_is1";

        private readonly LauncherPaths _paths;

        public WindowsSelfInstall(LauncherPaths paths)
        {
            _paths = paths;
        }

        public bool CanInstallItself => true;

        /// <summary>Where the installer put the launcher (its uninstall key's InstallLocation), or null when it isn't installed.</summary>
        public static string InstalledLocation()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath))
                {
                    var location = key?.GetValue("InstallLocation") as string;
                    return string.IsNullOrWhiteSpace(location) ? null : location;
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is IOException)
            {
                Log.Warn("Could not read the launcher's uninstall key.", ex);
                return null;
            }
        }

        public string InstalledExecutable()
        {
            var location = InstalledLocation();
            var exe = location == null ? null : Path.Combine(location, LauncherInfo.ExeName);
            return exe != null && File.Exists(exe) ? exe : null;
        }

        public bool RunsFromInstall() => LauncherInfo.SameFolder(InstalledLocation(), AppContext.BaseDirectory);

        /// <summary>The installer starts the installed launcher itself, on the saved channel: the arguments are not used.</summary>
        public async Task<StartRequest> InstallAsync(LauncherSelfUpdate updates, IReadOnlyList<string> launcherArguments,
            IProgress<double> progress, CancellationToken cancel)
        {
            var release = await updates.FetchLatestAsync(cancel);
            if (release == null || !release.HasSetup)
                throw new LauncherException("Installer not available", "The installer isn't published yet. Try again later; this copy still plays.");
            var setup = await updates.DownloadSetupAsync(release, _paths.DownloadsDir,
                progress == null ? null : new SyncProgress<DownloadProgress>(p => progress.Report(100 * p.Fraction)), cancel);
            var folder = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
            Log.Info($"Running {setup} to install the launcher and adopt {folder}.");
            return new StartRequest(setup, new[] { "/SILENT", "/NORESTART", "/ADOPT=" + folder });
        }

        public MoveHint MoveHint() => null;

        /// <summary>The Apps list shows the installer's version until told otherwise: tell it this one.</summary>
        public void RecordInstalledVersion()
        {
            if (!RunsFromInstall()) return;
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(UninstallKeyPath, writable: true))
                {
                    if (key == null) return;
                    if (!string.Equals(key.GetValue("DisplayVersion") as string, LauncherInfo.FileVersion, StringComparison.Ordinal))
                    {
                        key.SetValue("DisplayVersion", LauncherInfo.FileVersion);
                        Log.Info($"Apps list now shows version {LauncherInfo.FileVersion}.");
                    }
                }
            }
            catch (Exception ex) when (ex is System.Security.SecurityException || ex is UnauthorizedAccessException || ex is IOException)
            {
                Log.Warn("Could not update the Apps list version.", ex);
            }
        }
    }
}
