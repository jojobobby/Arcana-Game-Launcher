using System;
using System.IO;
using System.Linq;
using System.Reflection;

namespace GameLauncher
{
    /// <summary>
    /// Who the launcher is. The names here are what the operating system shows (on Windows the installer in
    /// installer/ArcanaLauncher.iss uses the same mutex and AppUserModelID). Where its files live differs per platform:
    /// Platform/LauncherPaths.cs. The game keeps its own data in folders named by the game.
    /// </summary>
    internal static class LauncherInfo
    {
        public const string Name = "Arcana Launcher";
        public const string Publisher = "Tidan Games LLC";
        /// <summary>The Windows executable, and the name of the Windows asset on every release.</summary>
        public const string ExeName = "ArcanaLauncher.exe";
        public const string AppUserModelId = "TidanGames.ArcanaLauncher";
        /// <summary>The release's one-launcher mutex; installer/ArcanaLauncher.iss AppMutex is the same name.</summary>
        public const string ReleaseMutexName = "TidanGames.ArcanaLauncher";
        public const string SupportUrl = "https://support.tidangames.com";

        /// <summary>"1.0.12" from the file version CI stamps (1.0.&lt;run&gt;.0); "1.0.0" for a local build.</summary>
        public static string Version { get; } = ReadVersion();

        /// <summary>The four-part file version ("1.0.12.0"): what the installer writes as the Apps list version.</summary>
        public static string FileVersion { get; } =
            typeof(LauncherInfo).Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version ?? "1.0.0.0";

        /// <summary>A CI release build (-p:ArcanaReleaseBuild=true). Only these update themselves from GitHub.</summary>
        public static bool IsReleaseBuild { get; } = string.Equals(
            typeof(LauncherInfo).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
                .FirstOrDefault(a => a.Key == "ArcanaReleaseBuild")?.Value, "true", StringComparison.OrdinalIgnoreCase);

        public static string UserAgent => "ArcanaLauncher/" + Version + (IsReleaseBuild ? "" : "-dev");

        /// <summary>
        /// One launcher per user session. A local build has its own mutex and data folder (below), so
        /// a developer's test build never refuses to start next to the player's own launcher, and never reads or changes
        /// its saved choice, log or downloads.
        /// </summary>
        public static string MutexName { get; } = ReleaseMutexName + (IsReleaseBuild ? "" : ".LocalBuild");
        public static string ShowEventName => MutexName + ".Show";

        public static string ExePath => Environment.ProcessPath;
        public static string ExeDir => AppContext.BaseDirectory;

        /// <summary>
        /// The launcher's folder name under the platform's data and cache folders. A local build has its own, so it never
        /// reads or changes a player's saved choice, log, downloads or game.
        /// </summary>
        public static string DataFolderName { get; } = Name + (IsReleaseBuild ? "" : " (local build)");

        public static bool SameFolder(string a, string b)
        {
            if (string.IsNullOrWhiteSpace(a) || string.IsNullOrWhiteSpace(b)) return false;
            try
            {
                // Linux file names are case-sensitive; Windows and macOS (by default) are not.
                return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)),
                    OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)
            {
                return false;
            }
        }

        private static string ReadVersion()
        {
            var file = typeof(LauncherInfo).Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version ?? "1.0.0.0";
            return System.Version.TryParse(file, out var parsed)
                ? parsed.Revision > 0 ? parsed.ToString(4) : parsed.ToString(3)
                : file;
        }
    }
}
