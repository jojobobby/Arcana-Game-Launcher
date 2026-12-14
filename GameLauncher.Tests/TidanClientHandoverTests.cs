using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace GameLauncher.Tests
{
    public class TidanClientHandoverTests
    {
        private const string Releases = "https://github.com/jojobobby/Tidan-Client-Releases/releases";
        private const string MetadataUrl = Releases + "/latest/download/launcher-metadata.json";
        private const string InstallerUrl = Releases + "/download/v0.1.0/TidanClientSetup.exe";
        private const string SetupBody = "tidan client setup bytes";
        private string _root;
        private string _downloads;
        private FakeServer _server;
        private FakePlatform _platform;
        private TidanClientHandover _handover;

        [SetUp]
        public void Setup()
        {
            _root = Path.Combine(Path.GetTempPath(), "arcana-handover-" + Guid.NewGuid());
            _downloads = Path.Combine(_root, "downloads");
            Directory.CreateDirectory(_root);
            _server = new FakeServer();
            _platform = new FakePlatform();
            _handover = new TidanClientHandover(_server.Client(), Releases, _platform, FakeServer.NoWait());
        }

        [TearDown]
        public void Cleanup()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, true);
        }

        /// <summary>The shape Tidan-Client-Releases publishes (v0.1.0-dev.2's launcher-metadata.json, values swapped).</summary>
        private static string Metadata(string setupBody = SetupBody, string setupSha256 = null) =>
            "{\n" +
            "  \"version\": \"0.1.0.0\",\n" +
            "  \"release_tag\": \"v0.1.0\",\n" +
            "  \"commit\": \"622838e48c34cfca778968cccfcef756da763e3c\",\n" +
            "  \"build_date\": \"2026-12-14T21:16:27Z\",\n" +
            "  \"file_name\": \"TidanClient.exe\",\n" +
            "  \"file_size\": 49644119,\n" +
            "  \"sha256\": \"8ab6c5a83bca6198665deb82d82b8a924baafef68ca73af387083e464f0ea81c\",\n" +
            "  \"setup_file_name\": \"TidanClientSetup.exe\",\n" +
            "  \"setup_size\": " + Encoding.UTF8.GetByteCount(setupBody) + ",\n" +
            "  \"setup_sha256\": \"" + (setupSha256 ?? FakeServer.Sha256(setupBody)) + "\",\n" +
            "  \"signed\": false,\n" +
            "  \"platforms\": {\n" +
            "    \"linux-x64\": {\n" +
            "      \"file_name\": \"TidanClient-linux-x64.tar.gz\",\n" +
            "      \"file_size\": 42058800,\n" +
            "      \"sha256\": \"7386bfbf865e4e9ae3879f1c194af90b1a659d8bd482d1ab8c62c8a40f6561fd\",\n" +
            "      \"signed\": false\n" +
            "    }\n" +
            "  }\n" +
            "}";

        [Test]
        public async Task NoProductionReleaseMeansNoOffer()
        {
            _server.Status(MetadataUrl, HttpStatusCode.NotFound);
            Assert.That(await _handover.CheckAsync(CancellationToken.None), Is.Null);
            Assert.That(_server.Requests, Is.EqualTo(new[] { MetadataUrl }));
        }

        [Test]
        public async Task AProductionReleaseIsOfferedWithItsInstaller()
        {
            _server.Text(MetadataUrl, Metadata());
            var offer = await _handover.CheckAsync(CancellationToken.None);

            Assert.That(offer, Is.Not.Null);
            Assert.That(offer.Action, Is.EqualTo(TidanClientAction.Install));
            Assert.That(offer.Version, Is.EqualTo("0.1.0.0"));
            Assert.That(offer.InstallerUrl, Is.EqualTo(InstallerUrl), "from the release's own tag");
            Assert.That(offer.InstallerFileName, Is.EqualTo("TidanClientSetup.exe"));
            Assert.That(offer.InstallerSize, Is.EqualTo(Encoding.UTF8.GetByteCount(SetupBody)));
            Assert.That(offer.InstallerSha256, Is.EqualTo(FakeServer.Sha256(SetupBody)));
            Assert.That(offer.ClientExe, Is.Null);
            Assert.That(_server.Requests, Is.EqualTo(new[] { MetadataUrl }), "checking downloads nothing else");
        }

        [Test]
        public async Task ANetworkFailureMeansNoOfferAndNoCrash()
        {
            _server.Route(MetadataUrl, (request, cancel) => throw new HttpRequestException("No such host is known (test)."));
            Assert.That(await _handover.CheckAsync(CancellationToken.None), Is.Null);
        }

        [TestCase(HttpStatusCode.ServiceUnavailable)]
        [TestCase(HttpStatusCode.Forbidden)]
        public async Task AnyOtherErrorAnswerMeansNoOffer(HttpStatusCode status)
        {
            _server.Status(MetadataUrl, status);
            Assert.That(await _handover.CheckAsync(CancellationToken.None), Is.Null);
        }

        [Test]
        public async Task BrokenMetadataMeansNoOffer()
        {
            _server.Text(MetadataUrl, "<html>rate limited</html>");
            Assert.That(await _handover.CheckAsync(CancellationToken.None), Is.Null, "not JSON");
            _server.Text(MetadataUrl, Metadata(setupSha256: "nope"));
            Assert.That(await _handover.CheckAsync(CancellationToken.None), Is.Null, "no valid installer hash");
        }

        [Test]
        public async Task TheInstallerIsDownloadedAndChecked()
        {
            _server.Text(MetadataUrl, Metadata());
            _server.Text(InstallerUrl, SetupBody);
            var offer = await _handover.CheckAsync(CancellationToken.None);

            var setup = await _handover.DownloadInstallerAsync(offer, _downloads, null, CancellationToken.None);

            Assert.That(setup, Is.EqualTo(Path.Combine(_downloads, "TidanClientSetup-0.1.0.0.exe")));
            Assert.That(File.ReadAllText(setup), Is.EqualTo(SetupBody));
        }

        [Test]
        public async Task AnInstallerThatFailsItsHashIsRefusedAndDeleted()
        {
            _server.Text(MetadataUrl, Metadata());
            _server.Text(InstallerUrl, "tidan client setup byteZ");   // same size, other bytes
            var offer = await _handover.CheckAsync(CancellationToken.None);

            Assert.ThrowsAsync<LauncherException>(() => _handover.DownloadInstallerAsync(offer, _downloads, null, CancellationToken.None));
            Assert.That(Directory.GetFiles(_downloads), Is.Empty, "neither the installer nor its .part is left");
        }

        [Test]
        public async Task AlreadyInstalledMeansOpenWithNoDownload()
        {
            _platform.Installed = Path.Combine(_root, "Tidan Client", "TidanClient.exe");
            _server.Text(MetadataUrl, Metadata());
            _server.Text(InstallerUrl, SetupBody);

            var offer = await _handover.CheckAsync(CancellationToken.None);

            Assert.That(offer.Action, Is.EqualTo(TidanClientAction.Open));
            Assert.That(offer.ClientExe, Is.EqualTo(_platform.Installed));
            Assert.ThrowsAsync<InvalidOperationException>(() => _handover.DownloadInstallerAsync(offer, _downloads, null, CancellationToken.None));
            Assert.That(_server.Requests, Is.EqualTo(new[] { MetadataUrl }), "the installer is never fetched");
        }

        [Test]
        public void TheWindowsPlatformFindsTidanClientOnlyWhenItsExeExists()
        {
            var exe = Path.Combine(_root, "Programs", "Tidan Client", "TidanClient.exe");
            var platform = new WindowsTidanClientPlatform(exe);
            Assert.That(platform.FindInstalledClient(), Is.Null);

            Directory.CreateDirectory(Path.GetDirectoryName(exe));
            File.WriteAllText(exe, "client");
            Assert.That(platform.FindInstalledClient(), Is.EqualTo(exe));
            Assert.That(platform.InstallerArguments, Is.EqualTo(new[] { "/SILENT" }), "no adopt argument");
            Assert.That(WindowsTidanClientPlatform.DefaultClientExe,
                Does.EndWith(Path.Combine("Programs", "Tidan Client", "TidanClient.exe")));
        }

        private sealed class FakePlatform : ITidanClientPlatform
        {
            public string Installed { get; set; }
            public string FindInstalledClient() => Installed;
            public IReadOnlyList<string> InstallerArguments { get; } = new[] { "/SILENT" };
        }
    }
}
