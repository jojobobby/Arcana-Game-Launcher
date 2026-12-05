using System;
using System.Collections.Generic;
using System.Formats.Tar;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using GameLauncher.Platform.Unix;
using NUnit.Framework;

namespace GameLauncher.Tests
{
    /// <summary>
    /// The .tar.gz packages macOS and Linux get (the game, and the launcher's own): what may be in one, and what an
    /// unpacked file keeps. Unpacking runs on every OS; the permission bits are checked where they exist.
    /// </summary>
    public class TarGzPackageTests
    {
        private string _folder;
        private string _target;

        [SetUp]
        public void Setup()
        {
            _folder = TestPlatforms.NewFolder("arcana-targz");
            _target = Path.Combine(_folder, "game");
        }

        [TearDown]
        public void Cleanup() => Directory.Delete(_folder, true);

        private void Unpack(params TarEntry[] entries) =>
            TarGzPackage.Unpack(TestPackages.Save(_folder, TestPackages.TarGz(entries)), _target);

        private string Unpacked(string relative) => Path.Combine(_target, relative.Replace('/', Path.DirectorySeparatorChar));

        [Test]
        public void UnpacksFilesAndFolders()
        {
            Unpack(TestPackages.Folder("licenses/"),
                TestPackages.File("Arcana", "game", UnixFiles.Executable),
                TestPackages.File("./lime.ndll", "native"),
                TestPackages.File("licenses/sdl2.txt", "zlib"),
                TestPackages.Folder("assets/empty/"));
            Assert.That(File.ReadAllText(Unpacked("Arcana")), Is.EqualTo("game"));
            Assert.That(File.ReadAllText(Unpacked("lime.ndll")), Is.EqualTo("native"), "a leading ./ is the folder itself");
            Assert.That(File.ReadAllText(Unpacked("licenses/sdl2.txt")), Is.EqualTo("zlib"));
            Assert.That(Directory.Exists(Unpacked("assets/empty")), Is.True);
        }

        [Test, Platform(Exclude = "Win")]
        public void AFileKeepsItsPermissionsButNeverSetuid()
        {
            if (OperatingSystem.IsWindows()) return;
            Unpack(TestPackages.File("Arcana", "game", UnixFiles.Executable),
                TestPackages.File("data.bin", "x", TestPackages.Regular),
                TestPackages.File("tool", "x", UnixFiles.Executable | UnixFileMode.SetUser | UnixFileMode.SetGroup | UnixFileMode.StickyBit));
            Assert.That(File.GetUnixFileMode(Unpacked("Arcana")), Is.EqualTo(UnixFiles.Executable), "0755");
            Assert.That(File.GetUnixFileMode(Unpacked("data.bin")), Is.EqualTo(TestPackages.Regular), "0644");
            Assert.That(File.GetUnixFileMode(Unpacked("tool")), Is.EqualTo(UnixFiles.Executable), "setuid, setgid and sticky dropped");
        }

        [TestCase(TarEntryType.SymbolicLink)]
        [TestCase(TarEntryType.HardLink)]
        public void ALinkFailsThePackage(TarEntryType kind)
        {
            var error = Assert.Throws<InvalidDataException>(() =>
                Unpack(TestPackages.File("Arcana", "game"), TestPackages.Link("evil", "/etc/passwd", kind)));
            Assert.That(error.Message, Does.Contain("evil"));
        }

        [Test]
        public void ADeviceFailsThePackage()
        {
            Assert.Throws<InvalidDataException>(() => Unpack(new PaxTarEntry(TarEntryType.Fifo, "pipe")));
        }

        [TestCase("../evil")]
        [TestCase("a/../../evil")]
        [TestCase("/etc/evil")]
        [TestCase("C:/evil")]
        [TestCase("a//b")]
        public void NothingLandsOutsideTheFolder(string name)
        {
            Assert.Throws<InvalidDataException>(() => Unpack(TestPackages.File(name, "x")));
            Assert.That(File.Exists(Path.Combine(_folder, "evil")), Is.False);
        }

        [Test]
        public void AFileTwiceFailsThePackage()
        {
            Assert.Throws<InvalidDataException>(() => Unpack(TestPackages.File("Arcana", "one"), TestPackages.File("./Arcana", "two")));
        }

        [Test]
        public void AFileWhereAFolderIsFailsThePackage()
        {
            Assert.Throws<InvalidDataException>(() => Unpack(TestPackages.Folder("Arcana/"), TestPackages.File("Arcana", "x")));
        }

        [Test]
        public void NotAPackageFails()
        {
            var path = TestPackages.Save(_folder, new byte[] { 1, 2, 3, 4 }, "broken.tar.gz");
            Assert.That(() => TarGzPackage.Unpack(path, _target), Throws.InstanceOf<InvalidDataException>());
        }
    }

    /// <summary>What each platform's server route serves and how its game starts (Platform/IGameClientFormat.cs).</summary>
    public class GameFormatTests
    {
        [Test]
        public void EachPlatformHasItsOwnRouteAndPackage()
        {
            Assert.That(TestPlatforms.Installer(LauncherChannel.Production, TestPlatforms.Windows).MetadataUrl,
                Is.EqualTo("https://app.tidansrealm.com/client/metadata"));
            Assert.That(TestPlatforms.Installer(LauncherChannel.Production, TestPlatforms.Linux).MetadataUrl,
                Is.EqualTo("https://app.tidansrealm.com/client/linux/metadata"));
            Assert.That(TestPlatforms.Installer(LauncherChannel.Development, TestPlatforms.Mac).DownloadUrl,
                Is.EqualTo("https://devapp.tidansrealm.com/client/mac/download"));
            Assert.That(TestPlatforms.Windows.PackageExtension, Is.EqualTo(".zip"));
            Assert.That(TestPlatforms.Linux.PackageExtension, Is.EqualTo(".tar.gz"));
            Assert.That(TestPlatforms.Mac.PackageExtension, Is.EqualTo(".tar.gz"));
        }

        [TestCase("Arcana", true)]
        [TestCase("Arcana.exe", false)]
        [TestCase("../Arcana", false)]
        [TestCase("bin/Arcana", false)]
        [TestCase("/usr/bin/Arcana", false)]
        [TestCase("", false)]
        public void LinuxStartsAPlainNameInTheGameFolder(string executable, bool accepted) =>
            Assert.That(TestPlatforms.Linux.IsAcceptableExecutable(executable), Is.EqualTo(accepted));

        [TestCase("Arcana.app", true)]
        [TestCase("Arcana", false)]
        [TestCase(".app", false)]
        [TestCase("../Arcana.app", false)]
        [TestCase("Arcana.exe", false)]
        public void MacOSStartsAnAppBundleInTheGameFolder(string executable, bool accepted) =>
            Assert.That(TestPlatforms.Mac.IsAcceptableExecutable(executable), Is.EqualTo(accepted));

        [Test]
        public void TheFileThatRuns()
        {
            Assert.That(TestPlatforms.Windows.LaunchFile("Arcana.exe"), Is.EqualTo("Arcana.exe"));
            Assert.That(TestPlatforms.Linux.LaunchFile("Arcana"), Is.EqualTo("Arcana"));
            Assert.That(TestPlatforms.Mac.LaunchFile("Arcana.app"), Is.EqualTo("Arcana.app/Contents/MacOS/Arcana"));
        }

        // The client writes its perf log relative to its working directory; a GUI start would give it "/" (read-only).
        [Test]
        public void TheGameStartsInItsOwnFolderOnEveryPlatform()
        {
            var folder = Path.Combine(Path.GetTempPath(), "Arcana");
            var linux = TestPlatforms.Linux.StartInfo(Path.Combine(folder, "Arcana"), folder);
            Assert.That(linux.FileName, Is.EqualTo(Path.Combine(folder, "Arcana")));
            Assert.That(linux.WorkingDirectory, Is.EqualTo(folder));
            Assert.That(linux.UseShellExecute, Is.False, "run directly, so the process found later is the game");

            var mac = TestPlatforms.Mac.StartInfo(Path.Combine(folder, "Arcana.app", "Contents", "MacOS", "Arcana"), folder);
            Assert.That(mac.WorkingDirectory, Is.EqualTo(folder), "the folder holding Arcana.app, never the bundle");
            Assert.That(mac.UseShellExecute, Is.False, "not through open, so the process found later is the game");

            var windows = TestPlatforms.Windows.StartInfo(Path.Combine(folder, "Arcana.exe"), folder);
            Assert.That(windows.WorkingDirectory, Is.EqualTo(folder));
            Assert.That(windows.UseShellExecute, Is.True, "as every Windows launcher started it");
        }

        [Test]
        public void TheServersMetadataIsReadTheSameWayForEveryPlatform()
        {
            var package = TestPackages.TarGz(TestPackages.File("Arcana", "game"));
            var linux = ClientMetadata.Parse(FakeServer.Metadata(package, executable: "Arcana", files: new[] { ("Arcana", "game") }),
                LauncherChannel.Production, TestPlatforms.Linux);
            Assert.That(linux.LaunchFile, Is.EqualTo("Arcana"));

            var mac = ClientMetadata.Parse(FakeServer.Metadata(package, executable: "Arcana.app",
                    files: new[] { ("Arcana.app/Contents/MacOS/Arcana", "game"), ("Arcana.app/Contents/Info.plist", "plist") }),
                LauncherChannel.Production, TestPlatforms.Mac);
            Assert.That(mac.LaunchFile, Is.EqualTo("Arcana.app/Contents/MacOS/Arcana"));
        }

        [Test]
        public void AMacFileListWithoutTheBundlesBinaryIsRefused()
        {
            var package = TestPackages.TarGz(TestPackages.File("Arcana", "game"));
            Assert.Throws<LauncherException>(() => ClientMetadata.Parse(
                FakeServer.Metadata(package, executable: "Arcana.app", files: new[] { ("Arcana.app/Contents/Info.plist", "plist") }),
                LauncherChannel.Production, TestPlatforms.Mac));
        }

        [Test]
        public void AWindowsClientIsNeverInstalledOnLinux()
        {
            var package = TestPackages.TarGz(TestPackages.File("Arcana.exe", "game"));
            Assert.Throws<LauncherException>(() => ClientMetadata.Parse(FakeServer.Metadata(package, executable: "Arcana.exe"),
                LauncherChannel.Production, TestPlatforms.Linux));
        }
    }

    /// <summary>The whole install against a fake server, the way a Linux or macOS launcher does it.</summary>
    public class UnixInstallTests
    {
        private string _temp;
        private string _root;
        private FakeServer _server;

        [SetUp]
        public void Setup()
        {
            _temp = TestPlatforms.NewFolder("arcana-unix-install");
            _root = Path.Combine(_temp, "data");
            _server = new FakeServer();
        }

        [TearDown]
        public void Cleanup() => Directory.Delete(_temp, true);

        private ClientInstaller Installer(Platform.IGameClientFormat format) =>
            new ClientInstaller(_server.Client(), LauncherChannel.Production, format, _root, Path.Combine(_temp, "downloads"),
                FakeServer.NoWait(new List<TimeSpan>()), folder => false, volume => null, TimeSpan.FromMilliseconds(300),
                path => "/");

        private void Publish(Platform.IGameClientFormat format, string executable, params (string Name, string Body, UnixFileMode Mode)[] files)
        {
            var package = TestPackages.TarGz(files.Select(f => TestPackages.File(f.Name, f.Body, f.Mode)).ToArray());
            var route = "https://app.tidansrealm.com" + format.Route;
            _server.Text(route + "/metadata", FakeServer.Metadata(package, executable: executable,
                files: files.Select(f => (f.Name, f.Body)).ToArray()));
            _server.Bytes(route + "/download", package, "\"" + FakeServer.Sha256(package) + "\"");
        }

        [Test]
        public async Task LinuxInstallsArcanaReadyToRun()
        {
            Publish(TestPlatforms.Linux, "Arcana", ("Arcana", "game", UnixFiles.Executable), ("lime.ndll", "native", TestPackages.Regular));
            var installer = Installer(TestPlatforms.Linux);
            await installer.InstallAsync(await installer.FetchMetadataAsync(), null);

            var game = Path.Combine(_root, "Arcana", "Arcana");
            Assert.That(installer.Inspect().Health, Is.EqualTo(InstallHealth.Ready));
            Assert.That(installer.ReadInstalled().ExePath, Is.EqualTo(game));
            Assert.That(File.Exists(Path.Combine(_root, "Arcana", ClientInstaller.VersionFileName)), Is.True, "beside Arcana");
            if (!OperatingSystem.IsWindows())
                Assert.That(File.GetUnixFileMode(game) & UnixFileMode.UserExecute, Is.EqualTo(UnixFileMode.UserExecute));
            Assert.That(await installer.VerifyAsync(installer.ReadInstalled(), null, null, default), Is.Empty);
        }

        [Test]
        public async Task MacOSInstallsTheBundleAndKeepsItsOwnFilesOutsideIt()
        {
            Publish(TestPlatforms.Mac, "Arcana.app",
                ("Arcana.app/Contents/Info.plist", "plist", TestPackages.Regular),
                ("Arcana.app/Contents/MacOS/Arcana", "game", UnixFiles.Executable),
                ("Arcana.app/Contents/Resources/lime.ndll", "native", TestPackages.Regular));
            var installer = Installer(TestPlatforms.Mac);
            await installer.InstallAsync(await installer.FetchMetadataAsync(), null);

            var folder = Path.Combine(_root, "Arcana");
            Assert.That(installer.Inspect().Health, Is.EqualTo(InstallHealth.Ready));
            Assert.That(installer.ReadInstalled().ExePath, Is.EqualTo(Path.Combine(folder, "Arcana.app", "Contents", "MacOS", "Arcana")));
            // A file added inside the bundle would break its signature seal: the stamp sits beside Arcana.app.
            Assert.That(File.Exists(Path.Combine(folder, ClientInstaller.VersionFileName)), Is.True);
            Assert.That(File.Exists(Path.Combine(folder, ClientInstaller.ManifestFileName)), Is.True);
            Assert.That(Directory.GetFiles(Path.Combine(folder, "Arcana.app"), "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/')).OrderBy(f => f, StringComparer.Ordinal),
                Is.EqualTo(new[] { "Arcana.app/Contents/Info.plist", "Arcana.app/Contents/MacOS/Arcana", "Arcana.app/Contents/Resources/lime.ndll" }));
        }

        [Test]
        public async Task APackageWithALinkInstallsNothing()
        {
            var package = TestPackages.TarGz(TestPackages.File("Arcana", "game", UnixFiles.Executable), TestPackages.Link("lib", "/usr/lib"));
            _server.Text("https://app.tidansrealm.com/client/linux/metadata", FakeServer.Metadata(package, executable: "Arcana"));
            _server.Bytes("https://app.tidansrealm.com/client/linux/download", package, "\"" + FakeServer.Sha256(package) + "\"");
            var installer = Installer(TestPlatforms.Linux);
            var metadata = await installer.FetchMetadataAsync();
            var error = Assert.ThrowsAsync<LauncherException>(() => installer.InstallAsync(metadata, null));
            Assert.That(error.Message, Does.Contain("could not be unpacked"));
            Assert.That(installer.Inspect().Health, Is.EqualTo(InstallHealth.NotInstalled));
        }
    }
}
