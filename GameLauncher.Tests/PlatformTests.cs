using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using GameLauncher.Platform;
using GameLauncher.Platform.Unix;
using GameLauncher.Platform.Windows;
using NUnit.Framework;

namespace GameLauncher.Tests
{
    public class LogTests
    {
        [TestCase(@"C:\Users\Jordan\AppData\Local\Arcana Launcher\logs", @"%LOCALAPPDATA%\Arcana Launcher\logs")]
        [TestCase(@"c:/users/jordan/appdata/local/x", @"%LOCALAPPDATA%/x")]
        [TestCase(@"C:\Users\Jordan\Downloads\ArcanaLauncher.exe", @"%USERPROFILE%\Downloads\ArcanaLauncher.exe")]
        [TestCase("signed in as Jordan.", "signed in as %USERNAME%.")]
        [TestCase("Jordanna stays", "Jordanna stays")]
        public void TheWindowsUserNameNeverReachesTheLog(string text, string scrubbed) =>
            Assert.That(LogScrubbing.Windows(@"C:\Users\Jordan\AppData\Local", @"C:\Users\Jordan", "Jordan").Apply(text),
                Is.EqualTo(scrubbed));

        [TestCase("/home/jordan", "/home/jordan/.local/share/Arcana Launcher/logs", "~/.local/share/Arcana Launcher/logs")]
        [TestCase("/Users/jordan", "/Users/jordan/Library/Caches/Arcana Launcher", "~/Library/Caches/Arcana Launcher")]
        [TestCase("/home/jordan", "running as jordan.", "running as $USER.")]
        [TestCase("/home/jordan", "jordanna stays", "jordanna stays")]
        public void TheUnixUserNameNeverReachesTheLog(string home, string text, string scrubbed) =>
            Assert.That(LogScrubbing.Unix(home, "jordan").Apply(text), Is.EqualTo(scrubbed));

        [Test]
        public void AShortUserNameIsLeftAlone() =>
            Assert.That(LogScrubbing.Windows(null, null, "io").Apply("an io error"), Is.EqualTo("an io error"));

        [Test]
        public void TheLogRollsAtOneMegabyteAndKeepsThree()
        {
            var folder = TestPlatforms.NewFolder("arcana-log");
            try
            {
                Log.Init(folder);
                var line = new string('x', 2000);
                for (var i = 0; i < 1600; i++) Log.Info(line);   // a bit over 3 MB
                var files = Directory.GetFiles(folder).Select(Path.GetFileName).OrderBy(n => n, StringComparer.Ordinal).ToArray();
                Assert.That(files, Is.EqualTo(new[] { "launcher.1.log", "launcher.2.log", "launcher.log" }));
                Assert.That(files.Select(f => new FileInfo(Path.Combine(folder, f)).Length), Has.All.LessThan(Log.MaxBytes + 4096));
            }
            finally
            {
                Log.Init(Path.GetTempPath());
                Directory.Delete(folder, true);
            }
        }
    }

    public class GameProcessesTests
    {
        [Test, Platform("Win")]
        public void FindsAGameRunningFromItsFolderAndNowhereElseOnWindows()
        {
            if (!OperatingSystem.IsWindows()) return;
            var folder = TestPlatforms.NewFolder("arcana-game");
            var exe = Path.Combine(folder, "PING.EXE");
            File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), exe);
            using (var process = Process.Start(new ProcessStartInfo(exe, "-n 30 127.0.0.1") { UseShellExecute = false, CreateNoWindow = true }))
            {
                try
                {
                    Thread.Sleep(300);
                    Assert.That(GameProcesses.AnyRunningFrom(folder, "PING", WindowsGameFormat.ImagePath), Is.True);
                    Assert.That(GameProcesses.AnyRunningFrom(folder + "-other", "PING", WindowsGameFormat.ImagePath), Is.False);
                    Assert.That(GameProcesses.AnyRunningFrom(folder, "Arcana", WindowsGameFormat.ImagePath), Is.False);
                }
                finally
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
            Assert.That(GameProcesses.AnyRunningFrom(folder, "PING", WindowsGameFormat.ImagePath), Is.False);
            Directory.Delete(folder, true);
        }

        // The game as the Linux package ships it: <game folder>/Arcana, found through /proc/<pid>/exe.
        [Test, Platform("Linux")]
        public void FindsAGameRunningFromItsFolderAndNowhereElseOnLinux()
        {
            if (OperatingSystem.IsWindows()) return;
            var folder = TestPlatforms.NewFolder("arcana-game");
            var game = Path.Combine(folder, "Arcana");
            File.Copy("/bin/sleep", game);
            File.SetUnixFileMode(game, UnixFiles.Executable);
            var format = new LinuxGameFormat();
            using (var process = Process.Start(new ProcessStartInfo(game, "30") { UseShellExecute = false }))
            {
                try
                {
                    Thread.Sleep(300);
                    Assert.That(format.AnyRunningFrom(folder), Is.True);
                    Assert.That(format.AnyRunningFrom(folder + "-other"), Is.False);
                }
                finally
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
            Assert.That(format.AnyRunningFrom(folder), Is.False);
            Directory.Delete(folder, true);
        }
    }

    /// <summary>
    /// One launcher per session, on whichever OS runs the tests: the named mutex and events on Windows, the lock file and
    /// Unix socket elsewhere. Names and folders of their own, so the tests never block or wake a real launcher.
    /// </summary>
    [NonParallelizable]
    public class InstanceGuardTests
    {
        private string _folder;
        private IInstanceGuard _guard;

        [SetUp]
        public void Setup()
        {
            _folder = TestPlatforms.NewFolder("arcana-instance");
            _guard = Make(Path.Combine(_folder, "data"));
        }

        [TearDown]
        public void Cleanup() => Directory.Delete(_folder, true);

        private IInstanceGuard Make(string dataDir)
        {
            if (OperatingSystem.IsWindows())
                return new WindowsInstanceGuard("TidanGames.ArcanaLauncher.Test." + Guid.NewGuid().ToString("N"));
            return new UnixInstanceGuard(dataDir, TestPlatforms.SocketDir);
        }

        // Another thread stands in for another process: a Windows mutex can be taken again by the thread that holds it.
        private static IDisposable TryOnAnotherThread(IInstanceGuard guard, TimeSpan wait)
        {
            IDisposable taken = null;
            var other = new Thread(() =>
            {
                taken = guard.TryAcquire(wait);
                taken?.Dispose();
            });
            other.Start();
            other.Join();
            return taken;
        }

        [Test]
        public void ASecondLauncherCannotTakeTheLockUntilTheFirstLetsGo()
        {
            using (var first = _guard.TryAcquire(TimeSpan.Zero))
            {
                Assert.That(first, Is.Not.Null);
                Assert.That(TryOnAnotherThread(_guard, TimeSpan.Zero), Is.Null);
            }
            Assert.That(TryOnAnotherThread(_guard, TimeSpan.Zero), Is.Not.Null, "disposed means the lock is free");
        }

        [Test]
        public void ALauncherThatJustUpdatedWaitsForTheOldOneToLetGo()
        {
            using (var taken = new ManualResetEventSlim())
            {
                // The old launcher holds the lock for a moment, then lets go on its own thread (a mutex must be).
                var old = new Thread(() =>
                {
                    using (_guard.TryAcquire(TimeSpan.Zero))
                    {
                        taken.Set();
                        Thread.Sleep(400);
                    }
                });
                old.Start();
                Assert.That(taken.Wait(TimeSpan.FromSeconds(5)), Is.True);
                using (var waited = _guard.TryAcquire(TimeSpan.FromSeconds(5)))
                    Assert.That(waited, Is.Not.Null);
                old.Join();
            }
        }

        [Test]
        public void ASecondStartWakesTheFirst()
        {
            var name = "Show." + Guid.NewGuid().ToString("N");
            using (var woken = new ManualResetEventSlim())
            using (_guard.Listen(name, woken.Set))
            {
                Assert.That(_guard.Signal(name), Is.True);
                Assert.That(woken.Wait(TimeSpan.FromSeconds(5)), Is.True);
            }
        }

        [Test]
        public void NobodyListeningMeansTheSignalIsNotDelivered()
        {
            var name = "Show." + Guid.NewGuid().ToString("N");
            Assert.That(_guard.Signal(name), Is.False);
            using (_guard.Listen(name, () => { }))
            {
            }
            Assert.That(_guard.Signal(name), Is.False, "a listener that stopped hears nothing");
        }

        [Test, Platform(Exclude = "Win")]
        public void ASocketLeftByALauncherThatDiedDoesNotBlockTheNextOne()
        {
            if (OperatingSystem.IsWindows()) return;
            var guard = new UnixInstanceGuard(Path.Combine(_folder, "data"), TestPlatforms.SocketDir);
            const string name = "Show";
            File.WriteAllText(guard.SocketPath(name), "left behind");
            Assert.That(guard.Signal(name), Is.False);
            using (var woken = new ManualResetEventSlim())
            using (guard.Listen(name, woken.Set))
            {
                const UnixFileMode others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.OtherRead | UnixFileMode.OtherWrite;
                Assert.That(File.GetUnixFileMode(guard.SocketPath(name)) & others, Is.EqualTo((UnixFileMode)0), "only this user may connect");
                Assert.That(guard.Signal(name), Is.True);
                Assert.That(woken.Wait(TimeSpan.FromSeconds(5)), Is.True);
            }
            Assert.That(File.Exists(guard.SocketPath(name)), Is.False, "the socket goes with its listener");
        }

        [Test, Platform(Exclude = "Win")]
        public void ALocalBuildAndAReleaseBuildNeverShareALockOrASocket()
        {
            if (OperatingSystem.IsWindows()) return;
            var release = new UnixInstanceGuard(Path.Combine(_folder, "Arcana Launcher"), TestPlatforms.SocketDir);
            var local = new UnixInstanceGuard(Path.Combine(_folder, "Arcana Launcher (local build)"), TestPlatforms.SocketDir);
            Assert.That(local.SocketPath("Show"), Is.Not.EqualTo(release.SocketPath("Show")));
            // macOS allows 104 bytes for a socket path: the name stays short whatever the data folder.
            Assert.That(Path.GetFileName(release.SocketPath("Show")).Length, Is.LessThanOrEqualTo(37));
            using (var held = release.TryAcquire(TimeSpan.Zero))
            {
                Assert.That(held, Is.Not.Null);
                Assert.That(TryOnAnotherThread(local, TimeSpan.Zero), Is.Not.Null);
            }
        }
    }

    public class LocalBuildTests
    {
        [Test]
        public void ALocalBuildNeverSharesTheReleasesLockOrFolder()
        {
            // The test assembly runs a local build: it must not be able to block, or be blocked by, a player's launcher.
            Assert.That(LauncherInfo.IsReleaseBuild, Is.False);
            Assert.That(LauncherInfo.MutexName, Is.Not.EqualTo(LauncherInfo.ReleaseMutexName));
            Assert.That(LauncherInfo.DataFolderName, Is.EqualTo("Arcana Launcher (local build)"));
            Assert.That(LauncherPlatform.Current.Paths.DataDir, Does.EndWith(Path.DirectorySeparatorChar + "Arcana Launcher (local build)"));
            Assert.That(LauncherPlatform.Current.Paths.DownloadsDir, Does.Contain("Arcana Launcher (local build)"));
        }
    }

    public class LauncherPathsTests
    {
        // Exactly where every Windows launcher since 1.0.10 keeps its files, so an installed launcher updates into this one.
        [Test, Platform("Win")]
        public void WindowsKeepsTheFoldersItAlwaysHad()
        {
            var paths = LauncherPaths.ForWindows(@"C:\Users\me\AppData\Local", @"C:\Users\me\AppData\Local\Programs\Arcana Launcher",
                "Arcana Launcher");
            Assert.That(paths.DataDir, Is.EqualTo(@"C:\Users\me\AppData\Local\Arcana Launcher"));
            Assert.That(paths.SettingsFile, Is.EqualTo(@"C:\Users\me\AppData\Local\Arcana Launcher\settings.json"));
            Assert.That(paths.LogsDir, Is.EqualTo(@"C:\Users\me\AppData\Local\Arcana Launcher\logs"));
            Assert.That(paths.DownloadsDir, Is.EqualTo(@"C:\Users\me\AppData\Local\Arcana Launcher\downloads"));
            Assert.That(paths.GameRoot, Is.EqualTo(@"C:\Users\me\AppData\Local\Programs\Arcana Launcher"), "the game sits beside the exe");
        }

        [Test, Platform(Exclude = "Win")]
        public void MacOSUsesApplicationSupportAndCaches()
        {
            var paths = LauncherPaths.ForMac("/Users/me", "Arcana Launcher");
            Assert.That(paths.DataDir, Is.EqualTo("/Users/me/Library/Application Support/Arcana Launcher"));
            Assert.That(paths.SettingsFile, Is.EqualTo("/Users/me/Library/Application Support/Arcana Launcher/settings.json"));
            Assert.That(paths.LogsDir, Is.EqualTo("/Users/me/Library/Application Support/Arcana Launcher/logs"));
            Assert.That(paths.DownloadsDir, Is.EqualTo("/Users/me/Library/Caches/Arcana Launcher/downloads"));
            Assert.That(paths.GameRoot, Is.EqualTo(paths.DataDir), "never inside the signed app bundle");
        }

        [TestCase(null, null, "/home/me/.local/share/Arcana Launcher", "/home/me/.cache/Arcana Launcher/downloads")]
        [TestCase("", "", "/home/me/.local/share/Arcana Launcher", "/home/me/.cache/Arcana Launcher/downloads")]
        [TestCase("relative/data", "relative/cache", "/home/me/.local/share/Arcana Launcher", "/home/me/.cache/Arcana Launcher/downloads")]
        [TestCase("/data", "/cache", "/data/Arcana Launcher", "/cache/Arcana Launcher/downloads")]
        [Platform(Exclude = "Win")]
        public void LinuxFollowsTheXdgFolders(string dataHome, string cacheHome, string data, string downloads)
        {
            var paths = LauncherPaths.ForLinux("/home/me", dataHome, cacheHome, "Arcana Launcher");
            Assert.That(paths.DataDir, Is.EqualTo(data));
            Assert.That(paths.DownloadsDir, Is.EqualTo(downloads));
            Assert.That(paths.GameRoot, Is.EqualTo(data));
            Assert.That(paths.SettingsFile, Is.EqualTo(data + "/settings.json"));
        }

        [TestCase("/run/user/1000", true)]
        [TestCase("run/user", false)]
        [TestCase("", false)]
        [TestCase(null, false)]
        [TestCase(@"C:\Users", false)]
        public void OnlyAnAbsoluteUnixPathCounts(string path, bool absolute) =>
            Assert.That(LauncherPaths.IsAbsolute(path), Is.EqualTo(absolute));
    }
}
