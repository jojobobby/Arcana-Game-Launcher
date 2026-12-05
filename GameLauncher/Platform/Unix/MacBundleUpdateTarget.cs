using System;
using System.IO;

namespace GameLauncher.Platform.Unix
{
    /// <summary>
    /// macOS: the whole Arcana Launcher.app. The release's ArcanaLauncher-mac-&lt;arch&gt;.app.tar.gz holds the bundle at
    /// its root; it is unpacked beside the running bundle and swapped in as a folder (macOS lets a running app's bundle be
    /// renamed). Files the launcher unpacks carry no quarantine flag, so the new bundle starts without a Gatekeeper prompt.
    ///
    /// It cannot update in place when macOS runs it from a temporary read-only copy (App Translocation: a quarantined app
    /// opened straight from Downloads or the disk image) or from a folder the player may not write to. Then the window
    /// asks the player to move it to Applications (MacSelfInstall); installing and playing the game still work, because
    /// the game lives in Application Support.
    /// </summary>
    internal sealed class MacBundleUpdateTarget : ILauncherUpdateTarget
    {
        private readonly string _exe;
        private readonly string _downloadsDir;

        public MacBundleUpdateTarget(string exe, string downloadsDir, string assetKey)
        {
            _exe = exe;
            _downloadsDir = downloadsDir;
            AssetKey = assetKey;
            InstallPath = BundleOf(exe);
        }

        public string AssetKey { get; }
        public string IdentityFile => _exe;
        /// <summary>The .app holding the running executable, or null when it runs outside a bundle (a developer's build).</summary>
        public string InstallPath { get; }
        public string Executable => _exe;

        /// <summary>The bundle of an executable at &lt;X&gt;.app/Contents/MacOS/&lt;name&gt;, else null.</summary>
        public static string BundleOf(string exe)
        {
            var macOs = Path.GetDirectoryName(exe);
            var contents = macOs == null ? null : Path.GetDirectoryName(macOs);
            var bundle = contents == null ? null : Path.GetDirectoryName(contents);
            return bundle != null && Path.GetFileName(macOs) == "MacOS" && Path.GetFileName(contents) == "Contents" &&
                   bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
                ? bundle
                : null;
        }

        /// <summary>True for a bundle macOS runs from a randomized read-only copy.</summary>
        public static bool IsTranslocated(string bundle) =>
            bundle != null && bundle.Contains("/AppTranslocation/", StringComparison.Ordinal);

        public string WhyNotWritable()
        {
            if (InstallPath == null) return "it does not run from an app bundle";
            if (IsTranslocated(InstallPath))
                return "macOS runs it from a temporary read-only copy (App Translocation), because it was opened from " +
                       "Downloads or the disk image instead of Applications";
            return UnixWritable.WhyNot(Path.GetDirectoryName(InstallPath));
        }

        public string DownloadPath(LauncherRelease release) => Path.Combine(_downloadsDir, "launcher", release.Sha256 + ".app.tar.gz");

        public string Stage(string download)
        {
            var unpacked = InstallPath + ".unpack";
            var staged = InstallPath + ".new";
            LauncherFiles.DeletePath(unpacked);
            LauncherFiles.DeletePath(staged);
            try
            {
                TarGzPackage.Unpack(download, unpacked);
                var bundles = Directory.GetDirectories(unpacked, "*.app");
                if (bundles.Length != 1)
                    throw new InvalidDataException($"The release's package holds {bundles.Length} app bundles, not one.");
                // The same executable inside: <bundle>/Contents/MacOS/ArcanaLauncher.
                var inside = Path.GetRelativePath(InstallPath, _exe);
                if (!File.Exists(Path.Combine(bundles[0], inside)))
                    throw new InvalidDataException($"The release's app bundle has no {inside}.");
                Directory.Move(bundles[0], staged);
                return staged;
            }
            finally
            {
                LauncherFiles.DeletePath(unpacked);
            }
        }
    }
}
