using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GameLauncher.Platform;
using GameLauncher.Platform.Unix;
using GameLauncher.Platform.Windows;
using NUnit.Framework;

namespace GameLauncher.Tests
{
    /// <summary>
    /// launcher-metadata.json as build-launcher.yml writes it: the Windows exe at the top level (what every Windows
    /// launcher since 1.0.10 reads), the macOS and Linux assets under "platforms".
    /// </summary>
    public class LauncherReleaseTests
    {
        internal static string Metadata(string windowsExe, string key = null, string fileName = null, byte[] asset = null,
            string launcherBody = null) =>
            "{ \"version\": \"1.0.12.0\", \"release_tag\": \"v1.0.12.0\", \"file_name\": \"ArcanaLauncher.exe\", \"file_size\": " +
            Encoding.UTF8.GetByteCount(windowsExe) + ", \"sha256\": \"" + FakeServer.Sha256(windowsExe) + "\"" +
            (key == null ? "" : ", \"platforms\": { \"" + key + "\": { \"file_name\": \"" + fileName + "\", \"file_size\": " +
                asset.Length + ", \"sha256\": \"" + FakeServer.Sha256(asset) + "\", \"launcher_sha256\": \"" +
                FakeServer.Sha256(launcherBody) + "\" } }") + " }";

        private static readonly byte[] Asset = { 1, 2, 3 };

        [Test]
        public void WindowsReadsTheTopLevelAsAlways()
        {
            var release = LauncherRelease.Parse(Metadata("exe", "linux-x64", "ArcanaLauncher-linux-x64.tar.gz", Asset, "binary"));
            Assert.That(release.FileName, Is.EqualTo("ArcanaLauncher.exe"));
            Assert.That(release.Sha256, Is.EqualTo(FakeServer.Sha256("exe")));
            Assert.That(release.LauncherSha256, Is.EqualTo(release.Sha256), "the download is the launcher");
            Assert.That(release.AssetUrl("https://x/releases"), Is.EqualTo("https://x/releases/download/v1.0.12.0/ArcanaLauncher.exe"));
        }

        [Test]
        public void OtherPlatformsReadTheirOwnEntry()
        {
            var release = LauncherRelease.Parse(Metadata("exe", "osx-arm64", "ArcanaLauncher-mac-arm64.app.tar.gz", Asset, "binary"), "osx-arm64");
            Assert.That(release.FileName, Is.EqualTo("ArcanaLauncher-mac-arm64.app.tar.gz"));
            Assert.That(release.Size, Is.EqualTo(3));
            Assert.That(release.Sha256, Is.EqualTo(FakeServer.Sha256(Asset)));
            Assert.That(release.LauncherSha256, Is.EqualTo(FakeServer.Sha256("binary")), "compared with the running executable");
            Assert.That(release.AssetUrl("https://x/releases"),
                Is.EqualTo("https://x/releases/download/v1.0.12.0/ArcanaLauncher-mac-arm64.app.tar.gz"));
        }

        [Test]
        public void AReleaseWithoutThisPlatformIsNoUpdate()
        {
            Assert.Throws<InvalidDataException>(() => LauncherRelease.Parse(Metadata("exe"), "linux-x64"));
            Assert.Throws<InvalidDataException>(() =>
                LauncherRelease.Parse(Metadata("exe", "osx-x64", "ArcanaLauncher-mac-x64.app.tar.gz", Asset, "binary"), "linux-x64"));
        }

        /// <summary>
        /// launcher-metadata.json as the build-launcher workflow's release job writes it: the Windows job's file with the
        /// macOS and Linux jobs' entries merged in (from a run of those steps; the Windows values are made up).
        /// </summary>
        private const string WorkflowMetadata = @"{
  ""version"": ""1.0.999.0"",
  ""release_tag"": ""v1.0.999.0"",
  ""commit"": ""0000000000000000000000000000000000000000"",
  ""build_date"": ""2026-12-05T09:00:00Z"",
  ""file_name"": ""ArcanaLauncher.exe"",
  ""file_size"": 49600000,
  ""sha256"": ""1111111111111111111111111111111111111111111111111111111111111111"",
  ""setup_file_name"": ""ArcanaLauncherSetup.exe"",
  ""setup_size"": 51000000,
  ""setup_sha256"": ""2222222222222222222222222222222222222222222222222222222222222222"",
  ""signed"": false,
  ""platforms"": {
    ""osx-arm64"": {
      ""file_name"": ""ArcanaLauncher-mac-arm64.app.tar.gz"",
      ""file_size"": 44314064,
      ""sha256"": ""aeea1fd5e5cf9a5881aa2af4c6b210a4e23b90bb39fed12006c918ba985d1bd3"",
      ""launcher_sha256"": ""dec504ef8229c4392f5cf75850b3040e87ddb3ed6f782584256662006a231f3b"",
      ""download_file_name"": ""ArcanaLauncher-mac-arm64.dmg"",
      ""download_size"": 1048576,
      ""download_sha256"": ""821683d734c4cc79d87eb9f174b3e99e1c2925703fca289795e7585bac56dbc6"",
      ""signed"": false
    },
    ""osx-x64"": {
      ""file_name"": ""ArcanaLauncher-mac-x64.app.tar.gz"",
      ""file_size"": 45992210,
      ""sha256"": ""ed1bdab86b0a748be6bed9007b3de2c2ab1f93aa767ad19f2c5d177b2c31f888"",
      ""launcher_sha256"": ""be69d64a9cb268160f4716731ccdae69d6efb59450199bfb205ad3677a03292a"",
      ""download_file_name"": ""ArcanaLauncher-mac-x64.dmg"",
      ""download_size"": 1048576,
      ""download_sha256"": ""638826d08252c166ed77c1aeb76bb64542225f3d598e2cf35addd61ac1c6bb68"",
      ""signed"": false
    },
    ""linux-x64"": {
      ""file_name"": ""ArcanaLauncher-linux-x64.tar.gz"",
      ""file_size"": 41805886,
      ""sha256"": ""8f298fb0a457b52ee4a991ade33bf222d5722e381f2392d46881f22a3bf5e806"",
      ""launcher_sha256"": ""2fcad03a5a9cc413db4e66a2cf2543f9de8d8d3cd90b45e1e5b6f93b251428e2"",
      ""download_file_name"": ""ArcanaLauncher-linux-x64.tar.gz"",
      ""download_size"": 41805886,
      ""download_sha256"": ""8f298fb0a457b52ee4a991ade33bf222d5722e381f2392d46881f22a3bf5e806"",
      ""signed"": false
    }
  }
}";

        [TestCase(null, "ArcanaLauncher.exe", "1111111111111111111111111111111111111111111111111111111111111111")]
        [TestCase("osx-arm64", "ArcanaLauncher-mac-arm64.app.tar.gz", "dec504ef8229c4392f5cf75850b3040e87ddb3ed6f782584256662006a231f3b")]
        [TestCase("osx-x64", "ArcanaLauncher-mac-x64.app.tar.gz", "be69d64a9cb268160f4716731ccdae69d6efb59450199bfb205ad3677a03292a")]
        [TestCase("linux-x64", "ArcanaLauncher-linux-x64.tar.gz", "2fcad03a5a9cc413db4e66a2cf2543f9de8d8d3cd90b45e1e5b6f93b251428e2")]
        public void EveryPlatformReadsTheMetadataTheWorkflowWrites(string key, string file, string launcherSha256)
        {
            var release = LauncherRelease.Parse(WorkflowMetadata, key);
            Assert.That(release.Version, Is.EqualTo("1.0.999.0"));
            Assert.That(release.FileName, Is.EqualTo(file));
            Assert.That(release.LauncherSha256, Is.EqualTo(launcherSha256));
            Assert.That(release.AssetUrl("https://x/releases"), Is.EqualTo("https://x/releases/download/v1.0.999.0/" + file));
        }

        [TestCase("../ArcanaLauncher-linux-x64.tar.gz")]
        [TestCase("dir/ArcanaLauncher-linux-x64.tar.gz")]
        [TestCase("ArcanaLauncher-linux-x64.zip")]
        [TestCase("")]
        public void AnAssetThatIsNotAPlainTarGzNameIsRefused(string fileName) =>
            Assert.Throws<InvalidDataException>(() => LauncherRelease.Parse(Metadata("exe", "linux-x64", fileName, Asset, "binary"), "linux-x64"));
    }

    /// <summary>The Linux and macOS self-update halves: what is downloaded, what is staged, what is swapped.</summary>
    public class UnixSelfUpdateTests
    {
        private const string Releases = "https://github.com/jojobobby/Arcana-Game-Launcher/releases";
        private const string MetadataUrl = Releases + "/latest/download/launcher-metadata.json";
        private string _root;
        private FakeServer _server;

        [SetUp]
        public void Setup()
        {
            _root = TestPlatforms.NewFolder("arcana-unix-selfupdate");
            _server = new FakeServer();
        }

        [TearDown]
        public void Cleanup() => Directory.Delete(_root, true);

        private LauncherSelfUpdate Updates(ILauncherUpdateTarget target) =>
            new LauncherSelfUpdate(_server.Client(), Releases, target, instance: null, FakeServer.NoWait());

        private void Release(string key, string fileName, byte[] asset, string launcherBody)
        {
            _server.Text(MetadataUrl, LauncherReleaseTests.Metadata("windows exe", key, fileName, asset, launcherBody));
            _server.Bytes(Releases + "/download/v1.0.12.0/" + fileName, asset);
        }

        private string Write(string relative, string body)
        {
            var path = Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, body);
            return path;
        }

        [Test]
        public async Task LinuxDownloadsTheTarGzAndStagesTheBinaryBesideItself()
        {
            var exe = Write("ArcanaLauncher", "this launcher");
            var target = new LinuxBinaryUpdateTarget(exe, Path.Combine(_root, "cache"));
            Release("linux-x64", "ArcanaLauncher-linux-x64.tar.gz",
                TestPackages.TarGz(TestPackages.File("ArcanaLauncher", "the next launcher", UnixFiles.Executable)), "the next launcher");
            var updates = Updates(target);

            var release = await updates.CheckAsync(CancellationToken.None);
            Assert.That(release, Is.Not.Null);
            var staged = await updates.DownloadAsync(release, null, CancellationToken.None);

            Assert.That(staged, Is.EqualTo(exe + ".new"));
            Assert.That(File.ReadAllText(staged), Is.EqualTo("the next launcher"));
            Assert.That(File.ReadAllText(exe), Is.EqualTo("this launcher"), "nothing replaced yet");
            Assert.That(Directory.Exists(exe + ".unpack"), Is.False);
            if (!OperatingSystem.IsWindows())
                Assert.That(File.GetUnixFileMode(staged), Is.EqualTo(UnixFiles.Executable));
        }

        [Test]
        public async Task TheReleasedLinuxLauncherIsNotAnUpdateToItself()
        {
            var exe = Write("ArcanaLauncher", "this launcher");
            Release("linux-x64", "ArcanaLauncher-linux-x64.tar.gz",
                TestPackages.TarGz(TestPackages.File("ArcanaLauncher", "this launcher")), "this launcher");
            Assert.That(await Updates(new LinuxBinaryUpdateTarget(exe, _root)).CheckAsync(CancellationToken.None), Is.Null);
        }

        [Test]
        public async Task ALinuxPackageWithoutTheLauncherIsNeverStaged()
        {
            var exe = Write("ArcanaLauncher", "this launcher");
            Release("linux-x64", "ArcanaLauncher-linux-x64.tar.gz", TestPackages.TarGz(TestPackages.File("README", "x")), "the next launcher");
            var updates = Updates(new LinuxBinaryUpdateTarget(exe, _root));
            var release = await updates.CheckAsync(CancellationToken.None);
            var error = Assert.ThrowsAsync<LauncherException>(() => updates.DownloadAsync(release, null, CancellationToken.None));
            Assert.That(error.Message, Does.Contain("ArcanaLauncher"));
            Assert.That(File.Exists(exe + ".new"), Is.False);
        }

        private string MacExe() => Write("Applications/Arcana Launcher.app/Contents/MacOS/ArcanaLauncher", "this launcher");

        private static byte[] MacPackage(string body, string bundle = "Arcana Launcher.app") => TestPackages.TarGz(
            TestPackages.File(bundle + "/Contents/Info.plist", "plist"),
            TestPackages.File(bundle + "/Contents/MacOS/ArcanaLauncher", body, UnixFiles.Executable));

        [Test]
        public async Task MacOSStagesTheWholeBundleBesideItself()
        {
            var exe = MacExe();
            var target = new MacBundleUpdateTarget(exe, Path.Combine(_root, "cache"), "osx-arm64");
            var bundle = Path.Combine(_root, "Applications", "Arcana Launcher.app");
            Assert.That(target.InstallPath, Is.EqualTo(bundle));
            Assert.That(target.WhyNotWritable(), Is.Null);
            Release("osx-arm64", "ArcanaLauncher-mac-arm64.app.tar.gz", MacPackage("the next launcher"), "the next launcher");
            var updates = Updates(target);

            var release = await updates.CheckAsync(CancellationToken.None);
            var staged = await updates.DownloadAsync(release, null, CancellationToken.None);

            Assert.That(staged, Is.EqualTo(bundle + ".new"));
            Assert.That(File.ReadAllText(Path.Combine(staged, "Contents", "MacOS", "ArcanaLauncher")), Is.EqualTo("the next launcher"));
            Assert.That(File.ReadAllText(exe), Is.EqualTo("this launcher"));
            Assert.That(Directory.Exists(bundle + ".unpack"), Is.False);

            LauncherSelfUpdate.Swap(bundle, staged);
            Assert.That(File.ReadAllText(exe), Is.EqualTo("the next launcher"), "the bundle is swapped as a folder");
            Assert.That(File.ReadAllText(Path.Combine(bundle + ".old", "Contents", "MacOS", "ArcanaLauncher")), Is.EqualTo("this launcher"));

            LauncherSelfUpdate.Revert(bundle);
            Assert.That(File.ReadAllText(exe), Is.EqualTo("this launcher"), "a launcher that did not come up is rolled back");
            Assert.That(Directory.GetDirectories(Path.Combine(_root, "Applications")).Select(Path.GetFileName),
                Is.EqualTo(new[] { "Arcana Launcher.app" }));
        }

        [Test]
        public void TheOldBundleIsDeletedOnceTheNewLauncherIsUp()
        {
            var exe = MacExe();
            var bundle = MacBundleUpdateTarget.BundleOf(exe);
            Directory.CreateDirectory(Path.Combine(bundle + ".new", "Contents", "MacOS"));
            File.WriteAllText(Path.Combine(bundle + ".new", "Contents", "MacOS", "ArcanaLauncher"), "the next launcher");
            LauncherSelfUpdate.Swap(bundle, bundle + ".new");
            Directory.CreateDirectory(bundle + ".unpack");

            LauncherSelfUpdate.DeleteLeftovers(bundle);

            Assert.That(Directory.Exists(bundle + ".old"), Is.False);
            Assert.That(Directory.Exists(bundle + ".unpack"), Is.False);
            Assert.That(File.ReadAllText(exe), Is.EqualTo("the next launcher"));
        }

        [TestCase(2)]
        [TestCase(0)]
        public async Task AMacPackageThatIsNotOneLauncherBundleIsNeverStaged(int bundles)
        {
            var exe = MacExe();
            var package = bundles == 0
                ? TestPackages.TarGz(TestPackages.File("ArcanaLauncher", "x"))
                : TestPackages.TarGz(TestPackages.File("A.app/Contents/MacOS/ArcanaLauncher", "x"),
                    TestPackages.File("B.app/Contents/MacOS/ArcanaLauncher", "x"));
            Release("osx-x64", "ArcanaLauncher-mac-x64.app.tar.gz", package, "the next launcher");
            var updates = Updates(new MacBundleUpdateTarget(exe, _root, "osx-x64"));
            var release = await updates.CheckAsync(CancellationToken.None);
            Assert.ThrowsAsync<LauncherException>(() => updates.DownloadAsync(release, null, CancellationToken.None));
            Assert.That(Directory.Exists(MacBundleUpdateTarget.BundleOf(exe) + ".new"), Is.False);
        }

        [Test]
        public async Task ALauncherOutsideAnAppBundleNeverUpdatesItself()
        {
            var exe = Write("bin/ArcanaLauncher", "a developer's build");
            var target = new MacBundleUpdateTarget(exe, _root, "osx-arm64");
            Assert.That(target.InstallPath, Is.Null);
            Release("osx-arm64", "ArcanaLauncher-mac-arm64.app.tar.gz", MacPackage("the next launcher"), "the next launcher");
            Assert.That(await Updates(target).CheckAsync(CancellationToken.None), Is.Null);
            Assert.That(_server.Requests, Is.Empty, "nothing is even asked");
        }

        [TestCase("/Applications/Arcana Launcher.app/Contents/MacOS/ArcanaLauncher", "/Applications/Arcana Launcher.app")]
        [TestCase("/Users/me/Downloads/Arcana Launcher 2.app/Contents/MacOS/ArcanaLauncher", "/Users/me/Downloads/Arcana Launcher 2.app")]
        [TestCase("/Applications/Arcana Launcher.app/Contents/Resources/ArcanaLauncher", null)]
        [TestCase("/Users/me/bin/ArcanaLauncher", null)]
        [Platform(Exclude = "Win")]
        public void FindsTheBundleARunningExecutableBelongsTo(string exe, string bundle) =>
            Assert.That(MacBundleUpdateTarget.BundleOf(exe), Is.EqualTo(bundle));

        // Opened straight from Downloads or the disk image, macOS runs a quarantined app from a random read-only copy.
        [Test, Platform(Exclude = "Win")]
        public void ATranslocatedLauncherAsksToBeMovedToApplications()
        {
            const string exe = "/private/var/folders/x1/abc/T/AppTranslocation/4F2A/d/Arcana Launcher.app/Contents/MacOS/ArcanaLauncher";
            var target = new MacBundleUpdateTarget(exe, _root, "osx-arm64");
            Assert.That(MacBundleUpdateTarget.IsTranslocated(target.InstallPath), Is.True);
            Assert.That(target.WhyNotWritable(), Does.Contain("App Translocation"));

            var hint = new MacSelfInstall(target).MoveHint();
            Assert.That(hint, Is.Not.Null);
            Assert.That(hint.Title, Is.EqualTo("Move Arcana Launcher to Applications"));
            Assert.That(hint.FolderToShow, Is.EqualTo("/Applications"));
        }

        [Test]
        public void ALauncherThatCanUpdateWhereItIsAsksForNothing()
        {
            var target = new MacBundleUpdateTarget(MacExe(), _root, "osx-arm64");
            Assert.That(new MacSelfInstall(target).MoveHint(), Is.Null);
            Assert.That(new MacSelfInstall(new MacBundleUpdateTarget(Write("bin/ArcanaLauncher", "x"), _root, "osx-arm64")).MoveHint(), Is.Null);
        }

        // A launcher that never came up is rolled back, so a broken release can't leave players without one.
        [Test]
        public async Task ANewLauncherThatDoesNotComeUpIsRolledBack()
        {
            var exe = Write(OperatingSystem.IsWindows() ? "ArcanaLauncher.exe" : "ArcanaLauncher", "this launcher");
            // Stands in for a broken release: it exits at once on the arguments it is given.
            var broken = exe + ".new";
            // macOS keeps false only in /usr/bin; Linux has it in both.
            File.Copy(OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "PING.EXE")
                : File.Exists("/usr/bin/false") ? "/usr/bin/false" : "/bin/false", broken);
            ILauncherUpdateTarget target;
            IInstanceGuard guard;
            if (OperatingSystem.IsWindows())
            {
                target = new WindowsExeUpdateTarget(exe);
                guard = new WindowsInstanceGuard("TidanGames.ArcanaLauncher.Test." + Guid.NewGuid().ToString("N"));
            }
            else
            {
                File.SetUnixFileMode(broken, UnixFiles.Executable);
                target = new LinuxBinaryUpdateTarget(exe, _root);
                guard = new UnixInstanceGuard(Path.Combine(_root, "data"), TestPlatforms.SocketDir);
            }
            var updates = new LauncherSelfUpdate(_server.Client(), Releases, target, guard, FakeServer.NoWait());
            var letGo = 0;
            var takenBack = 0;

            var up = await updates.RestartIntoAsync(broken, "1.0.12.0", new[] { "--channel", "development" }, () => letGo++, () => takenBack++);

            Assert.That(up, Is.False);
            Assert.That(File.ReadAllText(exe), Is.EqualTo("this launcher"));
            Assert.That(letGo, Is.EqualTo(1));
            Assert.That(takenBack, Is.EqualTo(1));
            Assert.That(Directory.GetFiles(_root).Select(Path.GetFileName), Is.EqualTo(new[] { Path.GetFileName(exe) }), "no .old or .failed left");
        }

        // Linux lets a running binary be renamed, which the whole Linux self-update rests on.
        [Test, Platform("Linux")]
        public void ARunningBinaryCanBeSwappedOut()
        {
            if (OperatingSystem.IsWindows()) return;
            var running = Path.Combine(_root, "ArcanaLauncher");
            File.Copy("/bin/sleep", running);
            File.SetUnixFileMode(running, UnixFiles.Executable);
            using (var process = Process.Start(new ProcessStartInfo(running, "30") { UseShellExecute = false }))
            {
                try
                {
                    Thread.Sleep(300);
                    File.WriteAllText(running + ".new", "the next launcher");
                    LauncherSelfUpdate.Swap(running, running + ".new");
                    Assert.That(File.ReadAllText(running), Is.EqualTo("the next launcher"));
                    Assert.That(process.HasExited, Is.False, "the old one keeps running from its renamed file");
                }
                finally
                {
                    process.Kill();
                    process.WaitForExit(5000);
                }
            }
        }
    }

    /// <summary>Linux installs itself into its data folder with an applications menu entry.</summary>
    public class LinuxSelfInstallTests
    {
        [Test]
        public void TheMenuEntryStartsTheInstalledLauncher()
        {
            var entry = LinuxSelfInstall.DesktopEntry("/home/me/.local/share/Arcana Launcher/ArcanaLauncher", "arcana-launcher", "Arcana Launcher");
            Assert.That(entry, Is.EqualTo(
                "[Desktop Entry]\n" +
                "Type=Application\n" +
                "Version=1.5\n" +
                "Name=Arcana Launcher\n" +
                "Comment=Install, update and play Arcana\n" +
                "Exec=\"/home/me/.local/share/Arcana Launcher/ArcanaLauncher\"\n" +
                "Icon=arcana-launcher\n" +
                "Terminal=false\n" +
                "Categories=Game;\n" +
                "StartupWMClass=ArcanaLauncher\n"));
        }

        // The Exec key's quoting, then the escaping every desktop entry string gets (freedesktop.org Desktop Entry 1.5).
        [TestCase("/a b/ArcanaLauncher", "\"/a b/ArcanaLauncher\"")]
        [TestCase("/a/$HOME", "\"/a/\\\\$HOME\"")]
        [TestCase("/a/`x`", "\"/a/\\\\`x\\\\`\"")]
        [TestCase("/a/\"q\"", "\"/a/\\\\\"q\\\\\"\"")]
        [TestCase("/a/b\\c", "\"/a/b\\\\\\\\c\"")]
        [TestCase("/a/100%", "\"/a/100%%\"")]
        public void APathWithAnyCharacterStaysOneArgument(string path, string exec) =>
            Assert.That(LinuxSelfInstall.ExecQuote(path), Is.EqualTo(exec));

        [Test]
        public void APathWithALineBreakIsRefused() =>
            Assert.Throws<ArgumentException>(() => LinuxSelfInstall.ExecQuote("/a\nb"));

        [Test]
        public async Task InstallsItselfTheMenuEntryAndTheIcon()
        {
            var home = TestPlatforms.NewFolder("arcana-linux-install");
            try
            {
                var dataHome = Path.Combine(home, "share");
                var data = Path.Combine(dataHome, "Arcana Launcher (test)");
                var paths = new LauncherPaths(data, Path.Combine(home, "cache"), data);
                var downloaded = Path.Combine(home, "Downloads", "ArcanaLauncher");
                Directory.CreateDirectory(Path.GetDirectoryName(downloaded));
                File.WriteAllText(downloaded, "the launcher");
                var install = new LinuxSelfInstall(paths, dataHome, downloaded, releaseBuild: true);
                Assert.That(install.RunsFromInstall(), Is.False);
                Assert.That(install.InstalledExecutable(), Is.Null);

                var start = await install.InstallAsync(null, new[] { "--channel", "development" }, null, CancellationToken.None);

                var installed = Path.Combine(data, "ArcanaLauncher");
                Assert.That(File.ReadAllText(installed), Is.EqualTo("the launcher"));
                Assert.That(install.InstalledExecutable(), Is.EqualTo(installed));
                Assert.That(File.Exists(installed + ".new"), Is.False);
                if (!OperatingSystem.IsWindows())
                    Assert.That(File.GetUnixFileMode(installed), Is.EqualTo(UnixFiles.Executable));

                var entry = File.ReadAllText(Path.Combine(dataHome, "applications", "arcana-launcher.desktop"));
                Assert.That(entry, Does.Contain("Exec=" + LinuxSelfInstall.ExecQuote(installed) + "\n"));
                Assert.That(entry, Does.Contain("Icon=arcana-launcher\n"));
                var icon = File.ReadAllBytes(Path.Combine(dataHome, "icons", "hicolor", "256x256", "apps", "arcana-launcher.png"));
                Assert.That(icon.Take(8), Is.EqualTo(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }), "a PNG");

                Assert.That(start.Executable, Is.EqualTo(installed));
                Assert.That(start.Arguments, Is.EqualTo(new[] { "--channel", "development", "--adopt", Path.GetDirectoryName(downloaded) }));
            }
            finally
            {
                Directory.Delete(home, true);
            }
        }

        [Test]
        public void ALocalBuildGetsAMenuEntryOfItsOwn()
        {
            var paths = new LauncherPaths("/data/Arcana Launcher (local build)", "/cache", "/data/Arcana Launcher (local build)");
            var install = new LinuxSelfInstall(paths, "/data", "/x/ArcanaLauncher", releaseBuild: false);
            Assert.That(Path.GetFileName(install.DesktopEntryPath), Is.EqualTo("arcana-launcher-local.desktop"));
            Assert.That(Path.GetFileName(install.IconPath), Is.EqualTo("arcana-launcher-local.png"));
        }
    }

    /// <summary>macOS and Linux keep the access code in a settings file only this user can read.</summary>
    [Platform(Exclude = "Win")]
    public class PrivateFileSecretStoreTests
    {
        [Test]
        public void TheSettingsFileIsReadableByThisUserOnly()
        {
            if (OperatingSystem.IsWindows()) return;
            var folder = TestPlatforms.NewFolder("arcana-secret");
            try
            {
                var path = Path.Combine(folder, LauncherPaths.SettingsFileName);
                File.WriteAllText(path, "{}");
                File.SetUnixFileMode(path, TestPackages.Regular);   // someone opened it up

                var store = new PrivateFileSecretStore();
                new LauncherSettings { Channel = "development", DevelopmentCode = "open-sesame" }.Save(path, store);

                Assert.That(File.GetUnixFileMode(path), Is.EqualTo(UnixFileMode.UserRead | UnixFileMode.UserWrite), "0600");
                var loaded = LauncherSettings.Load(path, store);
                Assert.That(loaded.DevelopmentCode, Is.EqualTo("open-sesame"));
                Assert.That(loaded.Channel, Is.EqualTo("development"));
                Assert.That(Directory.GetFiles(folder).Select(Path.GetFileName), Is.EqualTo(new[] { LauncherPaths.SettingsFileName }));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }
    }
}
