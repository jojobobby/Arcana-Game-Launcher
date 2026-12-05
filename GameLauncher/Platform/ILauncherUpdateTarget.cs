namespace GameLauncher.Platform
{
    /// <summary>
    /// What the running launcher is on disk and how a published release replaces it (Strategy, one per platform). The
    /// swap and rollback around it are the same everywhere (LauncherSelfUpdate):
    ///
    ///   Windows  ArcanaLauncher.exe, downloaded as it is, swapped as a file (unchanged since 1.0.10)
    ///   Linux    the ArcanaLauncher binary, out of ArcanaLauncher-linux-x64.tar.gz, swapped as a file
    ///   macOS    the whole Arcana Launcher.app, out of ArcanaLauncher-mac-&lt;arch&gt;.app.tar.gz, swapped as a folder
    /// </summary>
    internal interface ILauncherUpdateTarget
    {
        /// <summary>
        /// This platform's entry under "platforms" in launcher-metadata.json ("linux-x64", "osx-arm64", "osx-x64"), or
        /// null for the top-level fields every Windows launcher since 1.0.10 reads.
        /// </summary>
        string AssetKey { get; }

        /// <summary>The file whose SHA-256 says which release this launcher is: the running executable.</summary>
        string IdentityFile { get; }

        /// <summary>What a release replaces (the executable, or the app bundle), or null when there is nothing to replace.</summary>
        string InstallPath { get; }

        /// <summary>What to start once <see cref="InstallPath"/> holds the new release.</summary>
        string Executable { get; }

        /// <summary>Why the launcher cannot replace itself where it runs (logged, and on macOS shown), or null when it can.</summary>
        string WhyNotWritable();

        /// <summary>Where the release's asset is downloaded to.</summary>
        string DownloadPath(LauncherRelease release);

        /// <summary>
        /// Turns the verified download into the replacement, staged beside <see cref="InstallPath"/> (same volume, so the
        /// swap is a rename). Returns its path. InvalidDataException when the download does not hold a launcher.
        /// </summary>
        string Stage(string download);
    }
}
