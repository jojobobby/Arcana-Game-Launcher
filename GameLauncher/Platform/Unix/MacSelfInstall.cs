using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace GameLauncher.Platform.Unix
{
    /// <summary>
    /// macOS: the disk image holds Arcana Launcher.app and a link to Applications, and dragging one onto the other is the
    /// install. The launcher never installs itself. When it cannot update where it runs (App Translocation, or a folder
    /// the player may not write to), the window asks for the move to Applications; the game still installs and plays,
    /// because it lives in Application Support.
    /// </summary>
    internal sealed class MacSelfInstall : ISelfInstall
    {
        public const string Applications = "/Applications";

        /// <summary>The window's banner: one line of text, as every banner has (the window shows it in Preview too).</summary>
        public static readonly MoveHint Hint = new MoveHint("Move Arcana Launcher to Applications",
            "Drag it into Applications so it can update itself.", "Open Applications", Applications);

        private readonly MacBundleUpdateTarget _self;

        public MacSelfInstall(MacBundleUpdateTarget self)
        {
            _self = self;
        }

        public bool CanInstallItself => false;

        public string InstalledExecutable() => null;

        /// <summary>Wherever the bundle is, it is the launcher: there is no other install to point at.</summary>
        public bool RunsFromInstall() => true;

        public Task<StartRequest> InstallAsync(LauncherSelfUpdate updates, IReadOnlyList<string> launcherArguments,
            IProgress<double> progress, CancellationToken cancel) =>
            throw new NotSupportedException("On macOS the player drags Arcana Launcher into Applications.");

        public MoveHint MoveHint()
        {
            var bundle = _self.InstallPath;
            if (bundle == null) return null;
            var why = _self.WhyNotWritable();
            if (why == null) return null;
            // Already in Applications, which this user may not change: moving it again would not help.
            if (LauncherInfo.SameFolder(Path.GetDirectoryName(bundle), Applications))
            {
                Log.Warn($"Arcana Launcher is in {Applications} but can't update itself there: {why}.");
                return null;
            }
            Log.Info($"Asking to move Arcana Launcher to {Applications}: {why}.");
            return Hint;
        }

        public void RecordInstalledVersion()
        {
        }
    }
}
