using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using GameLauncher.Platform.Unix;
using GameLauncher.Platform.Windows;

namespace GameLauncher.Platform
{
    /// <summary>
    /// Everything that differs between Windows, macOS and Linux, built once at start-up (<see cref="Detect"/>, an Abstract
    /// Factory). The rest of the launcher talks only to these parts and never asks which OS it runs on.
    /// </summary>
    internal sealed class LauncherPlatform
    {
        private static LauncherPlatform _current;
        private readonly Func<string, string> _volumeOf;
        private readonly Func<string, ProcessStartInfo> _openFolder;

        public LauncherPlatform(string name, LauncherPaths paths, PlatformText text, IInstanceGuard instance,
            ISecretStore secrets, IGameClientFormat game, ILauncherUpdateTarget self, ISelfInstall install,
            LogScrubbing logScrubbing, Func<string, string> volumeOf, Func<string, ProcessStartInfo> openFolder)
        {
            Name = name;
            Paths = paths;
            Text = text;
            Instance = instance;
            Secrets = secrets;
            Game = game;
            Self = self;
            Install = install;
            LogScrubbing = logScrubbing;
            _volumeOf = volumeOf;
            _openFolder = openFolder;
        }

        /// <summary>The running platform, detected on first use.</summary>
        public static LauncherPlatform Current => _current ??= Detect();

        /// <summary>"Windows", "macOS" or "Linux", for the log.</summary>
        public string Name { get; }
        public LauncherPaths Paths { get; }
        public PlatformText Text { get; }
        /// <summary>One launcher at a time, and the signals between two launcher processes.</summary>
        public IInstanceGuard Instance { get; }
        /// <summary>How settings.json keeps the access code.</summary>
        public ISecretStore Secrets { get; }
        /// <summary>The game client this platform's server route serves, and how it is unpacked, started and found.</summary>
        public IGameClientFormat Game { get; }
        /// <summary>What the running launcher is on disk, and how a release replaces it.</summary>
        public ILauncherUpdateTarget Self { get; }
        /// <summary>How a copy run from elsewhere installs itself.</summary>
        public ISelfInstall Install { get; }
        /// <summary>The folders and name the log replaces.</summary>
        public LogScrubbing LogScrubbing { get; }

        /// <summary>The volume (drive or mount point) holding <paramref name="path"/>, for the disk space check.</summary>
        public string VolumeOf(string path) => _volumeOf(path);

        /// <summary>How to show <paramref name="folder"/> in the file manager (Explorer, Finder, or the desktop's own).</summary>
        public ProcessStartInfo OpenFolder(string folder) => _openFolder(folder);

        private static ProcessStartInfo Command(string command, string argument)
        {
            var start = new ProcessStartInfo(command) { UseShellExecute = false };
            start.ArgumentList.Add(argument);
            return start;
        }

        public static LauncherPlatform Detect()
        {
            var folder = LauncherInfo.DataFolderName;
            var exe = Environment.ProcessPath;
            if (OperatingSystem.IsWindows())
            {
                var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                var paths = LauncherPaths.ForWindows(localAppData, AppContext.BaseDirectory, folder);
                return new LauncherPlatform("Windows", paths, PlatformText.Windows, new WindowsInstanceGuard(),
                    new DpapiSecretStore(), new WindowsGameFormat(), new WindowsExeUpdateTarget(exe),
                    new WindowsSelfInstall(paths),
                    LogScrubbing.Windows(localAppData, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        Environment.UserName),
                    path => Path.GetPathRoot(Path.GetFullPath(path)),
                    dir => new ProcessStartInfo(dir) { UseShellExecute = true });
            }

            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var scrubbing = LogScrubbing.Unix(home, Environment.UserName);
            if (OperatingSystem.IsMacOS())
            {
                var paths = LauncherPaths.ForMac(home, folder);
                var self = new MacBundleUpdateTarget(exe, paths.DownloadsDir,
                    RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "osx-arm64" : "osx-x64");
                // $TMPDIR on macOS is a folder of this user's own (/var/folders/...), unlike /tmp.
                return new LauncherPlatform("macOS", paths, PlatformText.Mac,
                    new UnixInstanceGuard(paths.DataDir, Path.GetTempPath()), new PrivateFileSecretStore(),
                    new MacGameFormat(), self, new MacSelfInstall(self), scrubbing, UnixFiles.VolumeOf,
                    dir => Command("open", dir));
            }

            var xdgDataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
            var linux = LauncherPaths.ForLinux(home, xdgDataHome, Environment.GetEnvironmentVariable("XDG_CACHE_HOME"), folder);
            // $XDG_RUNTIME_DIR is this user's own (0700); without one, the shared temp folder (the socket itself is 0600).
            var runtimeDir = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
            var socketDir = LauncherPaths.IsAbsolute(runtimeDir) && Directory.Exists(runtimeDir) ? runtimeDir : Path.GetTempPath();
            return new LauncherPlatform("Linux", linux, PlatformText.Linux,
                new UnixInstanceGuard(linux.DataDir, socketDir), new PrivateFileSecretStore(), new LinuxGameFormat(),
                new LinuxBinaryUpdateTarget(exe, linux.DownloadsDir),
                new LinuxSelfInstall(linux, Path.GetDirectoryName(linux.DataDir), exe, LauncherInfo.IsReleaseBuild),
                scrubbing, UnixFiles.VolumeOf, dir => Command("xdg-open", dir));
        }
    }
}
