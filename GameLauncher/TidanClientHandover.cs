using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GameLauncher
{
    /// <summary>What the hand over button does: start the Tidan Client already installed, or install it first.</summary>
    internal enum TidanClientAction { Install, Open }

    /// <summary>A production Tidan Client release this launcher can hand the player over to.</summary>
    internal sealed class TidanClientOffer
    {
        public TidanClientAction Action { get; set; }
        public string Version { get; set; }
        public string InstallerUrl { get; set; }
        public string InstallerFileName { get; set; }
        public long InstallerSize { get; set; }
        public string InstallerSha256 { get; set; }
        /// <summary>The installed TidanClient.exe when <see cref="Action"/> is Open, else null.</summary>
        public string ClientExe { get; set; }
    }

    /// <summary>The operating system's part of the hand over: where Tidan Client lives and how its installer runs.</summary>
    internal interface ITidanClientPlatform
    {
        /// <summary>The installed Tidan Client for this user, or null when it is not installed.</summary>
        string FindInstalledClient();

        /// <summary>The arguments the Tidan Client installer runs with.</summary>
        IReadOnlyList<string> InstallerArguments { get; }
    }

    /// <summary>
    /// Windows: Tidan Client's installer (Inno Setup, per user, no admin) puts it in
    /// %LocalAppData%\Programs\Tidan Client\TidanClient.exe and runs with /SILENT. No adopt argument: Tidan Client finds
    /// this launcher's game folders by itself on its first start and never changes or removes this launcher.
    /// </summary>
    internal sealed class WindowsTidanClientPlatform : ITidanClientPlatform
    {
        private static readonly string[] Arguments = { "/SILENT" };
        private readonly string _clientExe;

        public WindowsTidanClientPlatform(string clientExe = null)
        {
            _clientExe = clientExe ?? DefaultClientExe;
        }

        public static string DefaultClientExe => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Tidan Client", "TidanClient.exe");

        public string FindInstalledClient() => File.Exists(_clientExe) ? _clientExe : null;

        public IReadOnlyList<string> InstallerArguments => Arguments;
    }

    /// <summary>
    /// The Arcana Launcher's last feature: once Tidan Client has a production release, offer it in place of this launcher.
    ///   1. read launcher-metadata.json from the release GitHub marks Latest on Tidan Client's releases repo. GitHub never
    ///      marks a prerelease Latest, so a 404 there means "no production release yet" and nothing is offered;
    ///   2. the Windows installer is the metadata's setup_file_name, setup_size and setup_sha256, downloaded from the
    ///      release's own tag (release_tag), the same contract as this launcher's own releases (LauncherRelease);
    ///   3. if Tidan Client is already installed for this user the offer is to open it, with no download.
    /// Any failure to read the metadata means no offer this run (logged as a warning), never an error for the player.
    /// </summary>
    internal sealed class TidanClientHandover
    {
        public const string GitHubReleases = "https://github.com/jojobobby/Tidan-Client-Releases/releases";

        private readonly HttpClient _http;
        private readonly string _releases;
        private readonly ITidanClientPlatform _platform;
        private readonly Downloader _downloader;

        public TidanClientHandover(HttpClient http, string releasesUrl, ITidanClientPlatform platform, RetryPolicy retry = null)
        {
            _http = http ?? throw new ArgumentNullException(nameof(http));
            _releases = (releasesUrl ?? throw new ArgumentNullException(nameof(releasesUrl))).TrimEnd('/');
            _platform = platform ?? throw new ArgumentNullException(nameof(platform));
            _downloader = new Downloader(http, null, retry ?? RetryPolicy.Default);
        }

        public string MetadataUrl => _releases + "/latest/download/launcher-metadata.json";

        public IReadOnlyList<string> InstallerArguments => _platform.InstallerArguments;

        /// <summary>The hand over to offer, or null when Tidan Client has no production release or the check failed.</summary>
        public async Task<TidanClientOffer> CheckAsync(CancellationToken cancel)
        {
            LauncherRelease release;
            try
            {
                using (var timeout = RetryPolicy.WithTimeout(cancel, RetryPolicy.RequestTimeout))
                using (var response = await _http.GetAsync(MetadataUrl, timeout.Token).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.NotFound)
                    {
                        Log.Info($"Tidan Client has no production release yet ({MetadataUrl} answered 404); no hand over.");
                        return null;
                    }
                    if (!response.IsSuccessStatusCode)
                    {
                        Log.Warn($"Tidan Client release check answered HTTP {(int)response.StatusCode}; no hand over this run.");
                        return null;
                    }
                    release = LauncherRelease.Parse(await response.Content.ReadAsStringAsync(timeout.Token).ConfigureAwait(false));
                }
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is JsonException || ex is InvalidDataException ||
                                       ex is OperationCanceledException && !cancel.IsCancellationRequested)
            {
                Log.Warn("Tidan Client release check failed; no hand over this run.", ex);
                return null;
            }

            if (!release.HasSetup)
            {
                Log.Warn($"Tidan Client release {release.Version} has no valid Windows installer (setup_file_name, setup_size, " +
                         "setup_sha256); no hand over this run.");
                return null;
            }

            var installed = _platform.FindInstalledClient();
            var offer = new TidanClientOffer
            {
                Action = installed != null ? TidanClientAction.Open : TidanClientAction.Install,
                Version = release.Version,
                InstallerUrl = release.SetupUrl(_releases),
                InstallerFileName = release.SetupFileName,
                InstallerSize = release.SetupSize,
                InstallerSha256 = release.SetupSha256,
                ClientExe = installed,
            };
            Log.Info(installed != null
                ? $"Tidan Client {release.Version} is out and installed at {installed}; offering to open it."
                : $"Tidan Client {release.Version} is out ({release.ReleaseTag ?? "latest"}); offering its installer " +
                  $"{offer.InstallerFileName} ({offer.InstallerSize} bytes, sha256 {offer.InstallerSha256}).");
            return offer;
        }

        /// <summary>
        /// Downloads the installer into <paramref name="folder"/>, resumable, and checks its size and SHA-256 before it
        /// takes its name. Bytes that fail the check are deleted and a LauncherException is thrown. Returns its path.
        /// </summary>
        public async Task<string> DownloadInstallerAsync(TidanClientOffer offer, string folder, IProgress<DownloadProgress> progress,
            CancellationToken cancel)
        {
            if (offer == null) throw new ArgumentNullException(nameof(offer));
            if (offer.Action != TidanClientAction.Install)
                throw new InvalidOperationException("Tidan Client is already installed: open it, do not download it.");
            var target = Path.Combine(folder, InstallerTargetName(offer));
            await _downloader.FetchAsync(offer.InstallerUrl, target, offer.InstallerSize, offer.InstallerSha256, null, progress, cancel)
                .ConfigureAwait(false);
            return target;
        }

        // "TidanClientSetup-0.1.0.2.exe": never a bare setup.exe, and a new release never resumes an older one's bytes.
        private static string InstallerTargetName(TidanClientOffer offer)
        {
            var name = Path.GetFileNameWithoutExtension(offer.InstallerFileName);
            var plainVersion = !string.IsNullOrEmpty(offer.Version) &&
                               offer.Version.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_');
            return name + (plainVersion ? "-" + offer.Version : "-" + offer.InstallerSha256.Substring(0, 12)) + ".exe";
        }
    }
}
