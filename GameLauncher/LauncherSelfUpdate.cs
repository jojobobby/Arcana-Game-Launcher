using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameLauncher.Platform;

namespace GameLauncher
{
    /// <summary>
    /// One published launcher: launcher-metadata.json on a GitHub release (.github/workflows/build-launcher.yml). The
    /// top-level fields are the Windows exe and installer, read by every Windows launcher since 1.0.10; "platforms" adds
    /// the macOS and Linux assets, which older launchers never look at:
    ///   "platforms": { "linux-x64": { "file_name", "file_size", "sha256", "launcher_sha256" }, "osx-arm64": {...}, ... }
    /// sha256 is the downloaded file's; launcher_sha256 the executable's inside it, which is what a running launcher can
    /// compare itself with. Each entry also names the file a player downloads (download_file_name, download_size,
    /// download_sha256: the disk image on macOS, the same tar.gz on Linux) and whether it is signed; the launcher reads
    /// neither.
    /// </summary>
    internal sealed class LauncherRelease
    {
        public const long MaxBytes = 256L * 1024 * 1024;

        public string Version { get; private set; }
        /// <summary>The release tag ("v1.0.12.0"); its files never change. Null on releases from before tags.</summary>
        public string ReleaseTag { get; private set; }
        /// <summary>The asset this platform downloads.</summary>
        public string FileName { get; private set; }
        public string Sha256 { get; private set; }
        public long Size { get; private set; }
        /// <summary>The SHA-256 of the launcher executable in the asset: equal to this launcher's own means it is current.</summary>
        public string LauncherSha256 { get; private set; }
        public string SetupFileName { get; private set; }
        public string SetupSha256 { get; private set; }
        public long SetupSize { get; private set; }
        public bool HasSetup => SetupFileName != null;

        public string AssetUrl(string releases) => FileUrl(releases, FileName);
        public string SetupUrl(string releases) => FileUrl(releases, SetupFileName);

        private string FileUrl(string releases, string file) =>
            ReleaseTag != null ? $"{releases}/download/{ReleaseTag}/{file}" : $"{releases}/latest/download/{file}";

        /// <param name="assetKey">The "platforms" entry to read, or null for the top-level Windows exe.</param>
        public static LauncherRelease Parse(string json, string assetKey = null)
        {
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                var release = new LauncherRelease
                {
                    Version = Text(root, "version"),
                    ReleaseTag = Text(root, "release_tag"),
                    SetupFileName = Text(root, "setup_file_name"),
                    SetupSha256 = Text(root, "setup_sha256")?.ToLowerInvariant(),
                    SetupSize = Number(root, "setup_size"),
                };
                if (assetKey == null)
                {
                    // As every Windows launcher reads it: the exe's name is fixed, the hash is the exe's own.
                    release.FileName = LauncherInfo.ExeName;
                    release.Sha256 = Text(root, "sha256")?.ToLowerInvariant();
                    release.Size = Number(root, "file_size");
                    release.LauncherSha256 = release.Sha256;
                }
                else
                {
                    if (!root.TryGetProperty("platforms", out var platforms) || platforms.ValueKind != JsonValueKind.Object ||
                        !platforms.TryGetProperty(assetKey, out var asset) || asset.ValueKind != JsonValueKind.Object)
                        throw new InvalidDataException($"launcher-metadata.json has no {assetKey} launcher.");
                    release.FileName = Text(asset, "file_name");
                    release.Sha256 = Text(asset, "sha256")?.ToLowerInvariant();
                    release.Size = Number(asset, "file_size");
                    release.LauncherSha256 = Text(asset, "launcher_sha256")?.ToLowerInvariant();
                    // It ends up in a URL path: a plain name only.
                    if (release.FileName == null || !GameFileNames.IsPlainName(release.FileName) ||
                        !release.FileName.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) ||
                        !ClientMetadata.IsSha256(release.LauncherSha256))
                        throw new InvalidDataException($"launcher-metadata.json has no valid {assetKey} file_name and launcher_sha256.");
                }
                if (!ClientMetadata.IsSha256(release.Sha256) || release.Size <= 0 || release.Size > MaxBytes)
                    throw new InvalidDataException("launcher-metadata.json has no valid sha256 and file_size.");
                // Both end up in a URL path: plain names only.
                if (release.ReleaseTag != null && !release.ReleaseTag.All(c => char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_'))
                    release.ReleaseTag = null;
                if (release.SetupFileName != null && (release.SetupFileName != Path.GetFileName(release.SetupFileName) ||
                        !release.SetupFileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                        !ClientMetadata.IsSha256(release.SetupSha256) || release.SetupSize <= 0 || release.SetupSize > MaxBytes))
                    release.SetupFileName = null;
                return release;
            }
        }

        private static string Text(JsonElement root, string name) =>
            root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String && value.GetString().Trim().Length > 0
                ? value.GetString().Trim()
                : null;

        private static long Number(JsonElement root, string name) =>
            root.TryGetProperty(name, out var value) && value.TryGetInt64(out var number) ? number : 0;
    }

    /// <summary>
    /// Keeps the launcher itself current from the launcher repo's GitHub releases (build-launcher.yml). A release build
    /// checks on every start and updates without asking:
    ///   1. read launcher-metadata.json from the release GitHub marks Latest; a launcher SHA-256 that differs from this
    ///      executable's is an update (so rolling the release back rolls launchers back);
    ///   2. download this platform's asset from that release's own tag, resumable, checked against size and SHA-256, and
    ///      stage it beside what it replaces (Platform/ILauncherUpdateTarget.cs);
    ///   3. rename the running launcher (exe or app bundle) to "&lt;name&gt;.old" and the staged one into its place; start
    ///      it with the same arguments plus --updated-from-pid, and wait until it signals that its window is up
    ///      (<see cref="StartedSignal"/>). If it doesn't, the old launcher goes back and this one carries on.
    /// The new process deletes the .old leftover once this one has exited. Every launcher from 1.0.10 on keeps this
    /// protocol; a launcher that cannot reach GitHub, or cannot write where it runs, still starts the game.
    /// </summary>
    internal sealed class LauncherSelfUpdate
    {
        public const string GitHubReleases = "https://github.com/jojobobby/Arcana-Game-Launcher/releases";
        public static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(45);

        private readonly HttpClient _http;
        private readonly string _releases;
        private readonly ILauncherUpdateTarget _target;
        private readonly IInstanceGuard _instance;
        private readonly Downloader _downloader;
        private string _currentSha;

        public LauncherSelfUpdate(HttpClient http, string releasesUrl, ILauncherUpdateTarget target, IInstanceGuard instance,
            RetryPolicy retry = null)
        {
            _http = http;
            _releases = releasesUrl.TrimEnd('/');
            _target = target;
            _instance = instance;
            _downloader = new Downloader(http, null, retry ?? RetryPolicy.Default);
        }

        public string MetadataUrl => _releases + "/latest/download/launcher-metadata.json";
        public static string OldPath(string installed) => installed + ".old";

        /// <summary>The signal a just-updated launcher sends the one that started it (a named event on Windows, as since 1.0.10).</summary>
        public static string StartedSignal(int oldProcessId) => LauncherInfo.MutexName + ".Started." + oldProcessId;

        /// <summary>The release to update to, or null when this launcher is current, cannot update where it runs, or the check failed (logged, never thrown).</summary>
        public async Task<LauncherRelease> CheckAsync(CancellationToken cancel)
        {
            try
            {
                var identity = _target.IdentityFile;
                if (string.IsNullOrEmpty(identity) || !File.Exists(identity) || _target.InstallPath == null)
                {
                    Log.Info($"Launcher self-update off: no installed launcher to replace ({identity ?? "no executable"}).");
                    return null;
                }
                var notWritable = _target.WhyNotWritable();
                if (notWritable != null)
                {
                    Log.Warn($"Launcher {LauncherInfo.Version} can't update itself: {notWritable}. Carrying on with this version.");
                    return null;
                }
                string json;
                using (var timeout = RetryPolicy.WithTimeout(cancel, RetryPolicy.RequestTimeout))
                    json = await _http.GetStringAsync(MetadataUrl, timeout.Token).ConfigureAwait(false);
                var release = LauncherRelease.Parse(json, _target.AssetKey);
                _currentSha ??= await Task.Run(() => Downloader.Sha256OfFile(identity), cancel).ConfigureAwait(false);
                if (string.Equals(release.LauncherSha256, _currentSha, StringComparison.OrdinalIgnoreCase))
                {
                    Log.Info($"Launcher {LauncherInfo.Version} is current (release {release.Version}, {_target.AssetKey ?? "windows"}).");
                    return null;
                }
                Log.Info($"Launcher update available: {LauncherInfo.Version} -> {release.Version} " +
                         $"({release.ReleaseTag ?? "latest"}, {release.FileName}, {release.Size} bytes).");
                return release;
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is JsonException || ex is InvalidDataException ||
                                       ex is IOException || ex is UnauthorizedAccessException ||
                                       ex is OperationCanceledException && !cancel.IsCancellationRequested)
            {
                Log.Warn($"Launcher update check against {MetadataUrl} failed; carrying on with this version.", ex);
                return null;
            }
        }

        /// <summary>The latest release's metadata, or null (for the installer download when there is no update).</summary>
        public async Task<LauncherRelease> FetchLatestAsync(CancellationToken cancel)
        {
            try
            {
                using (var timeout = RetryPolicy.WithTimeout(cancel, RetryPolicy.RequestTimeout))
                    return LauncherRelease.Parse(await _http.GetStringAsync(MetadataUrl, timeout.Token).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is JsonException || ex is InvalidDataException ||
                                       ex is OperationCanceledException && !cancel.IsCancellationRequested)
            {
                Log.Warn($"Could not read the latest launcher release from {MetadataUrl}.", ex);
                return null;
            }
        }

        /// <summary>Downloads and verifies the release's asset, and stages the new launcher beside this one. Returns its path.</summary>
        public async Task<string> DownloadAsync(LauncherRelease release, IProgress<DownloadProgress> progress, CancellationToken cancel)
        {
            var download = _target.DownloadPath(release);
            await _downloader.FetchAsync(release.AssetUrl(_releases), download, release.Size, release.Sha256, null, progress, cancel)
                .ConfigureAwait(false);
            try
            {
                return await Task.Run(() => _target.Stage(download), cancel).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is InvalidDataException || ex is FormatException)
            {
                throw new LauncherException("Launcher update failed", $"The downloaded launcher {release.FileName} could not be unpacked: {ex.Message}", ex);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new LauncherException("Launcher update failed", $"Couldn't stage the new launcher beside {_target.InstallPath}: {ex.Message}", ex);
            }
        }

        /// <summary>Downloads and verifies ArcanaLauncherSetup.exe into <paramref name="folder"/>. Returns its path.</summary>
        public async Task<string> DownloadSetupAsync(LauncherRelease release, string folder, IProgress<DownloadProgress> progress,
            CancellationToken cancel)
        {
            var target = Path.Combine(folder, Path.GetFileNameWithoutExtension(release.SetupFileName) + "-" + release.Version + ".exe");
            await _downloader.FetchAsync(release.SetupUrl(_releases), target, release.SetupSize, release.SetupSha256, null, progress, cancel)
                .ConfigureAwait(false);
            return target;
        }

        /// <summary>
        /// Swaps the staged release in, starts it, and waits for it to say its window is up. True: it is up, so this
        /// launcher closes. False: it did not come up; the old launcher is back in place and this one carries on, so a
        /// broken release can't leave players without a launcher. <paramref name="letGo"/> releases the one-launcher lock
        /// before the new one starts; <paramref name="takeBack"/> takes it again after a rollback.
        /// </summary>
        public async Task<bool> RestartIntoAsync(string staged, string version, IEnumerable<string> arguments, Action letGo, Action takeBack)
        {
            var installed = _target.InstallPath;
            // Nothing may be read from the install path once another launcher is there.
            LoadedAssemblies.LoadAll();
            Swap(installed, staged);
            var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using (_instance.Listen(StartedSignal(Environment.ProcessId), () => started.TrySetResult(true)))
            {
                letGo();
                Process process = null;
                try
                {
                    var start = new ProcessStartInfo(_target.Executable)
                    {
                        UseShellExecute = false,
                        WorkingDirectory = Path.GetDirectoryName(_target.Executable),
                    };
                    foreach (var argument in arguments) start.ArgumentList.Add(argument);
                    start.ArgumentList.Add("--updated-from-pid");
                    start.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));
                    process = Process.Start(start);
                    Log.Info($"Started launcher {version} (pid {process?.Id}); waiting for its window.");

                    var exited = process?.WaitForExitAsync() ?? Task.CompletedTask;
                    // Back on the caller's thread: on Windows the lock is a mutex, owned by the thread that takes it.
                    await Task.WhenAny(started.Task, exited, Task.Delay(StartTimeout));
                    if (started.Task.IsCompleted)
                    {
                        Log.Info("The new launcher is up; closing this one.");
                        return true;
                    }

                    Log.Error(process != null && process.HasExited
                        ? $"The new launcher exited with code {process.ExitCode} before opening its window."
                        : $"The new launcher did not open its window within {StartTimeout.TotalSeconds:0} s.");
                    if (process != null && !process.HasExited)
                    {
                        process.Kill();
                        process.WaitForExit(10000);
                    }
                }
                catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is InvalidOperationException)
                {
                    Log.Error($"Could not start the new launcher {_target.Executable}.", ex);
                }
                finally
                {
                    process?.Dispose();
                }
            }

            Revert(installed);
            takeBack();
            return false;
        }

        /// <summary>
        /// Puts <paramref name="staged"/> in place of the running launcher <paramref name="installed"/> (an exe, or an app
        /// bundle). Afterwards the old one is at <see cref="OldPath"/> until the new process deletes it. Nothing changes
        /// when it throws.
        /// </summary>
        public static void Swap(string installed, string staged)
        {
            var old = OldPath(installed);
            LauncherFiles.DeletePath(old);
            if (LauncherFiles.Exists(old))
                throw new LauncherException("Launcher update failed", "An earlier launcher is still closing. Try again in a moment.");
            try
            {
                LauncherFiles.Move(installed, old);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                throw new LauncherException("Launcher update failed",
                    $"{LauncherPlatform.Current.Text.OsName} did not let the launcher replace itself: " + ex.Message, ex);
            }
            try
            {
                LauncherFiles.Move(staged, installed);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                LauncherFiles.Move(old, installed);
                throw new LauncherException("Launcher update failed", "Couldn't move the new launcher into place: " + ex.Message, ex);
            }
        }

        /// <summary>Undoes <see cref="Swap"/> after the new launcher failed to start: the old one goes back.</summary>
        public static void Revert(string installed)
        {
            var old = OldPath(installed);
            if (!LauncherFiles.Exists(old)) return;
            var failed = installed + ".failed";
            LauncherFiles.DeletePath(failed);
            // The new process was just killed: its file can stay locked for a moment.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    LauncherFiles.Move(installed, failed);
                    break;
                }
                catch (Exception ex) when ((ex is IOException || ex is UnauthorizedAccessException) && attempt < 10)
                {
                    Log.Info($"The failed launcher is still locked ({ex.Message}); trying again.");
                    Thread.Sleep(500);
                }
            }
            LauncherFiles.Move(old, installed);
            LauncherFiles.DeletePath(failed);
            Log.Info("Put the previous launcher back.");
        }

        /// <summary>
        /// The new process's half: once the process that updated it has exited, delete the old launcher. Waits in the
        /// background; a file still locked is left for the next start.
        /// </summary>
        public static void CleanUpAfterUpdate(string installed, int oldProcessId)
        {
            Task.Run(() =>
            {
                try
                {
                    if (oldProcessId > 0)
                        using (var old = Process.GetProcessById(oldProcessId))
                            old.WaitForExit(60000);
                }
                catch (ArgumentException)
                {
                    Log.Info($"The launcher that updated this one (pid {oldProcessId}) has already exited.");
                }
                catch (InvalidOperationException ex)
                {
                    Log.Info($"Could not wait for the launcher that updated this one (pid {oldProcessId}): {ex.Message}");
                }
                DeleteLeftovers(installed);
            });
        }

        /// <summary>What an update left behind: the old launcher (.old), a failed one (.failed), an unpacked asset (.unpack).</summary>
        public static void DeleteLeftovers(string installed)
        {
            if (string.IsNullOrEmpty(installed)) return;
            LauncherFiles.DeletePath(OldPath(installed));
            LauncherFiles.DeletePath(installed + ".failed");
            LauncherFiles.DeletePath(installed + ".unpack");
        }
    }
}
