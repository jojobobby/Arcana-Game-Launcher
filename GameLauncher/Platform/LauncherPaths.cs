using System.IO;

namespace GameLauncher.Platform
{
    /// <summary>
    /// Where the launcher keeps its files on each platform. Windows is exactly what every release since 1.0.10 uses, so
    /// an existing install keeps working:
    ///
    ///   Windows  game folders beside the launcher exe (%LocalAppData%\Programs\Arcana Launcher\Arcana\ once installed)
    ///            data      %LocalAppData%\Arcana Launcher\            settings.json, logs\
    ///            downloads %LocalAppData%\Arcana Launcher\downloads\
    ///   macOS    data      ~/Library/Application Support/Arcana Launcher/   settings.json, logs/, Arcana/, Arcana-development/
    ///            downloads ~/Library/Caches/Arcana Launcher/downloads/
    ///   Linux    data      $XDG_DATA_HOME/Arcana Launcher/ (~/.local/share)  settings.json, logs/, Arcana/, Arcana-development/,
    ///                      and the installed launcher itself
    ///            downloads $XDG_CACHE_HOME/Arcana Launcher/downloads/ (~/.cache)
    ///
    /// A local build uses "Arcana Launcher (local build)" instead (LauncherInfo.DataFolderName), so it never touches a
    /// player's files.
    /// </summary>
    internal sealed class LauncherPaths
    {
        public const string SettingsFileName = "settings.json";

        public LauncherPaths(string dataDir, string downloadsDir, string gameRoot)
        {
            DataDir = dataDir;
            DownloadsDir = downloadsDir;
            GameRoot = gameRoot;
        }

        /// <summary>Settings and logs (and on macOS and Linux the game folders).</summary>
        public string DataDir { get; }
        public string LogsDir => Path.Combine(DataDir, "logs");
        public string SettingsFile => Path.Combine(DataDir, SettingsFileName);
        /// <summary>Game packages by SHA-256, resumable .part files, the last two kept.</summary>
        public string DownloadsDir { get; }
        /// <summary>The folder holding the game folders (Arcana, Arcana-development).</summary>
        public string GameRoot { get; }

        public static LauncherPaths ForWindows(string localAppData, string exeDir, string folderName)
        {
            var data = Path.Combine(localAppData, folderName);
            // Beside the launcher exe, not the working directory: a shortcut's "Start in" must not move the install.
            return new LauncherPaths(data, Path.Combine(data, "downloads"), exeDir);
        }

        // The launcher sits in /Applications, inside a signed bundle it must never write into: the game lives in the
        // data folder.
        public static LauncherPaths ForMac(string home, string folderName)
        {
            var data = Path.Combine(home, "Library", "Application Support", folderName);
            return new LauncherPaths(data, Path.Combine(home, "Library", "Caches", folderName, "downloads"), data);
        }

        /// <summary>The XDG base directories; an unset or relative variable means its default (the spec says to ignore it).</summary>
        public static LauncherPaths ForLinux(string home, string xdgDataHome, string xdgCacheHome, string folderName)
        {
            var dataHome = IsAbsolute(xdgDataHome) ? xdgDataHome : Path.Combine(home, ".local", "share");
            var cacheHome = IsAbsolute(xdgCacheHome) ? xdgCacheHome : Path.Combine(home, ".cache");
            var data = Path.Combine(dataHome, folderName);
            return new LauncherPaths(data, Path.Combine(cacheHome, folderName, "downloads"), data);
        }

        /// <summary>An absolute Unix path (checked as text, so the rule is the same wherever the tests run).</summary>
        public static bool IsAbsolute(string path) => !string.IsNullOrEmpty(path) && path[0] == '/';
    }
}
