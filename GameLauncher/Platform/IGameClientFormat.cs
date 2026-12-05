using System.Diagnostics;

namespace GameLauncher.Platform
{
    /// <summary>
    /// The game client as this platform's server route serves it (Strategy, one per platform; the contract is in the
    /// Arcana repo's client release tooling):
    ///
    ///   Windows  {server}/client/metadata        Arcana-client.zip    executable "Arcana.exe"   runs Arcana.exe
    ///   Linux    {server}/client/linux/metadata  Arcana-linux.tar.gz  executable "Arcana"       runs Arcana
    ///   macOS    {server}/client/mac/metadata    Arcana-mac.tar.gz    executable "Arcana.app"   runs Arcana.app/Contents/MacOS/Arcana
    ///
    /// The metadata has the same schema everywhere; manifest paths are relative to the game folder and use '/'. The
    /// launcher's own files (client-version.json, install-manifest.json) sit at the game folder's root, never inside a
    /// macOS bundle, whose signature seal any added file would break.
    /// </summary>
    internal interface IGameClientFormat
    {
        /// <summary>"/client", "/client/linux" or "/client/mac": the server answers {route}/metadata and {route}/download.</summary>
        string Route { get; }

        /// <summary>".zip" or ".tar.gz": how a downloaded package is named in the downloads folder.</summary>
        string PackageExtension { get; }

        /// <summary>Whether the metadata's <c>executable</c> is a plain name this launcher will start.</summary>
        bool IsAcceptableExecutable(string executable);

        /// <summary>The file that runs for <paramref name="executable"/>, relative to the game folder, '/' separated.</summary>
        string LaunchFile(string executable);

        /// <summary>Unpacks a verified package into the empty <paramref name="folder"/>. InvalidDataException for a bad package.</summary>
        void Unpack(string package, string folder);

        /// <summary>How to start <paramref name="launchFile"/> (a full path) with the game folder as working directory.</summary>
        ProcessStartInfo StartInfo(string launchFile, string gameFolder);

        /// <summary>True when the game runs from inside <paramref name="folder"/> (it must not be updated underneath it).</summary>
        bool AnyRunningFrom(string folder);
    }
}
