using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using GameLauncher.Dialogs;
using GameLauncher.Platform;
using GameLauncher.Platform.Unix;

namespace GameLauncher
{
    /// <summary>
    /// The launcher window. One job runs at a time (<see cref="_busy"/>):
    ///   Play       check the server's build; install, update or repair when needed; start the game; close
    ///   Update     the same without starting the game
    ///   Verify     hash every file against the manifest; repair what differs
    ///   Uninstall  remove the game files (the launcher stays)
    /// On open: a release build updates itself first (LauncherSelfUpdate), then the window shows what is installed, and
    /// polls the server every 15 s for its state and build. A copy run from outside its install offers to install itself.
    /// </summary>
    public partial class MainWindow : Window
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);
        private static readonly TimeSpan FadeDuration = TimeSpan.FromSeconds(2.5);
        private static readonly IBrush Cream = new ImmutableSolidColorBrush(Color.FromRgb(255, 248, 232));
        private static readonly IBrush Green = new ImmutableSolidColorBrush(Color.FromRgb(87, 214, 132));
        private static readonly IBrush Red = new ImmutableSolidColorBrush(Color.FromRgb(230, 84, 84));
        private static readonly IBrush Grey = new ImmutableSolidColorBrush(Color.FromRgb(123, 135, 144));
        private static readonly IBrush Amber = new ImmutableSolidColorBrush(Color.FromRgb(240, 190, 96));
        private static readonly string[] Backgrounds =
        {
            "avares://ArcanaLauncher/Assets/Title_Screen_0.png",
            "avares://ArcanaLauncher/Assets/Title_Screen_1.png",
            "avares://ArcanaLauncher/Assets/Title_Screen_2.png",
            "avares://ArcanaLauncher/Assets/Title_Screen_3.png",
        };

        private readonly LauncherPlatform _platform;
        private readonly LaunchOptions _options;
        private readonly InstanceLock _instance;
        // The server this window talks to and the install that goes with it. Both change together, only in
        // SwitchChannel, and only while no job runs: Live and Development never share a folder or a download.
        private LauncherChannel _channel;
        private ClientInstaller _installer;
        // What settings.json holds (the picked server, the development access code); saved whole on every change.
        private readonly LauncherSettings _settings;
        private readonly LauncherSelfUpdate _selfUpdate;
        private readonly DispatcherTimer _pollTimer;
        private readonly DispatcherTimer _backgroundTimer;
        private readonly List<long> _pings = new List<long>();

        private ClientMetadata _served;
        private string _servedETag;
        private bool _busy;
        private bool _polling;
        private bool _pollAgain;
        private bool _launcherUpdateFailed;
        private bool _closed;
        private CancellationTokenSource _work;
        private BannerKind _banner;
        private string _bannerFolder;
        private string _adoptedFrom;
        private bool _isBackgroundAActive = true;
        private int _backgroundIndex;
        private readonly Stopwatch _speedClock = new Stopwatch();
        private long _speedBytes;
        private double _speed;

        private enum BannerKind { None, Install, OpenInstalled, Adopted, Move }

        internal MainWindow(LauncherPlatform platform, LaunchOptions options, LauncherSettings settings, InstanceLock instance)
        {
            InitializeComponent();
            _platform = platform;
            _options = options;
            _instance = instance;
            _channel = options.Channel;
            _installer = InstallerFor(_channel);
            _settings = settings;
            App.Codes.Set(options.Resolve(LauncherChannel.Development).ServerUrl, _settings.DevelopmentCode);
            _selfUpdate = options.ReleasesUrl == null ? null
                : new LauncherSelfUpdate(App.Http, options.ReleasesUrl, platform.Self, platform.Instance);

            ShowChannel();
            LauncherVersionText.Text = "Launcher " + LauncherInfo.Version + (LauncherInfo.IsReleaseBuild ? "" : " (local build)");
            _pollTimer = new DispatcherTimer { Interval = PollInterval };
            _pollTimer.Tick += async (sender, args) => await PollAsync();
            _backgroundTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            _backgroundTimer.Tick += (sender, args) => FadeToNextBackground();
            ShowBackground(BackgroundImageA, LoadBackground(0));
            BackgroundImageA.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = FadeDuration } };
            BackgroundImageB.Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = FadeDuration } };
            CodeOverlay.AddHandler(KeyDownEvent, CodeOverlay_PreviewKeyDown, RoutingStrategies.Tunnel);

            Opened += Window_Opened;
            Closing += Window_Closing;
            Closed += (sender, e) => _closed = true;
        }

        private string Host => new Uri(_channel.ServerUrl).Host;

        private ClientInstaller InstallerFor(LauncherChannel channel) =>
            new ClientInstaller(App.Http, channel, _platform.Game, _platform.Paths.GameRoot, _platform.Paths.DownloadsDir);

        // ---- Live / Development -------------------------------------------------------------------------------

        // The window sets the two toggles itself; their changes mean a switch only when the player made them.
        private bool _showingChannel;

        private void ShowChannel()
        {
            _showingChannel = true;
            try
            {
                var live = _channel.Name == LauncherChannel.Production.Name;
                LiveButton.IsChecked = live;
                DevelopmentButton.IsChecked = !live;
                var test = _options.ServerOverride != null ? " (test server)" : "";
                ToolTip.SetTip(LiveButton, "Play on the live servers (" + new Uri(LauncherChannel.Production.ServerUrl).Host + ")" + test);
                ToolTip.SetTip(DevelopmentButton, "Play on the development servers (" + new Uri(LauncherChannel.Development.ServerUrl).Host + ")" + test);
            }
            finally
            {
                _showingChannel = false;
            }
        }

        // IsCheckedChanged, not Click: a keyboard, a screen reader and the mouse all land here. Clicking the selected one
        // only unchecks it, which ShowChannel puts back.
        private void Live_IsCheckedChanged(object sender, RoutedEventArgs e) => SegmentChanged(LiveButton, LauncherChannel.Production);

        private void Development_IsCheckedChanged(object sender, RoutedEventArgs e) => SegmentChanged(DevelopmentButton, LauncherChannel.Development);

        private void SegmentChanged(ToggleButton segment, LauncherChannel channel)
        {
            if (_showingChannel) return;
            if (segment.IsChecked == true) SwitchChannel(channel);
            else ShowChannel();
        }

        /// <summary>
        /// Moves the window to the other server: its own install folder (Arcana or Arcana-development), its own build
        /// check, and the choice saved for the next run. Downloads share one folder but are named by checksum, so the two
        /// builds never mix. Refused while a job runs, so an install of one never finishes into the other. A game already
        /// running keeps running: it is the other folder.
        /// </summary>
        private async void SwitchChannel(LauncherChannel target)
        {
            if (_busy || _unlocking || _channel.Name == target.Name)
            {
                ShowChannel();
                return;
            }
            var next = _options.Resolve(target);
            // Development opens only with its access code. A job may have started while the code was asked for.
            if (target.Name == LauncherChannel.Development.Name && (!await UnlockAsync(next) || _busy))
            {
                ShowChannel();
                return;
            }
            var previous = _channel.Name;
            _channel = next;
            _installer = InstallerFor(_channel);
            _served = null;
            _servedETag = null;
            _declinedCode = false;
            _pings.Clear();
            _settings.Channel = _channel.Name;
            _settings.Save(_platform.Paths.SettingsFile, _platform.Secrets);
            Log.Info($"Switched from {previous} to {_channel.Name} ({_channel.ServerUrl}); saved for the next run.");

            ShowChannel();
            _installer.CleanLeftovers();
            SetServerStatus(null, null);
            ShowIdle();
            await PollAsync();
        }

        // ---- The development access code ------------------------------------------------------------------------

        private const string WrongCodeText = "That code is not right.";
        private const string TooManyTriesText = "Too many wrong codes. Try again in 10 minutes.";

        // True from the first question to the server until the code panel closes: no second switch meanwhile.
        private bool _unlocking;
        // The player closed the code panel on this server: don't put it back up on every poll.
        private bool _declinedCode;
        // Set while the code panel waits for a click: true for Unlock, false for Cancel.
        private TaskCompletionSource<bool> _codeEntry;

        /// <summary>
        /// Whether <paramref name="channel"/>'s server will give this launcher its client: it asks for no code, the
        /// remembered one is still right, or the player enters the right one now. A server that does not answer counts
        /// as yes; the window then shows it offline and asks for the code when it is back (PollAsync).
        /// </summary>
        private async Task<bool> UnlockAsync(LauncherChannel channel)
        {
            _unlocking = true;
            LiveButton.IsEnabled = false;
            DevelopmentButton.IsEnabled = false;
            try
            {
                var installer = InstallerFor(channel);
                var answer = await installer.ProbeAccessAsync(null);
                if (answer == AccessAnswer.Allowed || answer == AccessAnswer.Unreachable) return true;
                return await AskForCodeAsync(installer, answer == AccessAnswer.TooManyTries ? TooManyTriesText : null);
            }
            finally
            {
                _unlocking = false;
                LiveButton.IsEnabled = !_busy;
                DevelopmentButton.IsEnabled = !_busy;
            }
        }

        /// <summary>
        /// Shows the code panel over the window until the server takes a code (remembered from then on) or the player
        /// cancels. Whatever code was remembered is forgotten first: the server just refused it.
        /// </summary>
        private async Task<bool> AskForCodeAsync(ClientInstaller installer, string error = null)
        {
            RememberCode(installer.Channel, null);
            CodeBox.Text = "";
            ShowCodeError(error);
            CodeOverlay.IsVisible = true;
            try
            {
                while (true)
                {
                    CodeBox.IsEnabled = true;
                    CodeUnlockButton.IsEnabled = true;
                    CodeBox.Focus();
                    _codeEntry = new TaskCompletionSource<bool>();
                    if (!await _codeEntry.Task) return false;

                    var typed = CodeBox.Text ?? "";
                    var code = AccessCodes.Clean(typed);
                    if (code == null)
                    {
                        ShowCodeError(string.IsNullOrWhiteSpace(typed) ? "Enter the access code." : WrongCodeText);
                        continue;
                    }
                    // The launcher knows the development code: a wrong one never reaches the server, so a typo is
                    // not one of the few guesses the server allows.
                    var known = installer.Channel.Name == LauncherChannel.Development.Name;
                    if (known && !AccessCodes.IsDevelopmentCode(code))
                    {
                        CodeBox.Text = "";
                        ShowCodeError(WrongCodeText);
                        continue;
                    }
                    CodeBox.IsEnabled = false;
                    CodeUnlockButton.IsEnabled = false;
                    switch (await installer.ProbeAccessAsync(code))
                    {
                        case AccessAnswer.Allowed:
                            RememberCode(installer.Channel, code);
                            Log.Info($"The {installer.Channel.Name} server took the access code; remembered for the next run.");
                            return true;
                        case AccessAnswer.Refused:
                            Log.Warn($"The {installer.Channel.Name} server refused the access code" +
                                     (known ? " this launcher was built with: the server's code is another one." : "."));
                            CodeBox.Text = "";
                            ShowCodeError(known ? "The server didn't take the code. Update Arcana Launcher." : WrongCodeText);
                            break;
                        case AccessAnswer.TooManyTries:
                            Log.Warn($"The {installer.Channel.Name} server refuses more access codes from here for a while.");
                            ShowCodeError(TooManyTriesText);
                            break;
                        default:
                            ShowCodeError("Can't reach the server. Try again.");
                            break;
                    }
                }
            }
            finally
            {
                _codeEntry = null;
                CodeOverlay.IsVisible = false;
                CodeBox.Text = "";
            }
        }

        private void ShowCodeError(string error)
        {
            CodeError.Text = error ?? "";
            CodeError.IsVisible = !string.IsNullOrEmpty(error);
        }

        // Sent with every /client/ request to that server from now on, and kept for the next run (ISecretStore).
        private void RememberCode(LauncherChannel channel, string code)
        {
            App.Codes.Set(channel.ServerUrl, code);
            if (channel.Name != LauncherChannel.Development.Name || _settings.DevelopmentCode == code) return;
            _settings.DevelopmentCode = code;
            _settings.Save(_platform.Paths.SettingsFile, _platform.Secrets);
        }

        private void CodeUnlock_Click(object sender, RoutedEventArgs e) => _codeEntry?.TrySetResult(true);

        private void CodeCancel_Click(object sender, RoutedEventArgs e) => _codeEntry?.TrySetResult(false);

        private void CodeOverlay_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                _codeEntry?.TrySetResult(false);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && CodeBox.IsFocused)
            {
                _codeEntry?.TrySetResult(true);
                e.Handled = true;
            }
        }

        // ---- Start-up -------------------------------------------------------------------------------------------

        private async void Window_Opened(object sender, EventArgs e)
        {
            // The window holds the focus, not its first button: Tab moves to the buttons, as it always did.
            Focus();
#if DEBUG
            if (_options.Preview != null)
            {
                Preview(_options.Preview);
                return;
            }
#endif
            _backgroundTimer.Start();
            if (_options.UpdatedFromPid > 0)
                SignalUpdatedLauncherStarted();
            _installer.CleanLeftovers();
            ShowIdle();
            SetServerStatus(null, null);

            if (await UpdateLauncherAsync())
                return;

            if (_options.AdoptFrom != null)
                AdoptOldInstall(_options.AdoptFrom);
            RefreshBanner();

            await PollAsync();
            _pollTimer.Start();
        }

        // The launcher that updated us waits for this before it exits (LauncherSelfUpdate).
        private void SignalUpdatedLauncherStarted()
        {
            if (!_platform.Instance.Signal(LauncherSelfUpdate.StartedSignal(_options.UpdatedFromPid)))
                Log.Warn($"The launcher that updated this one (pid {_options.UpdatedFromPid}) was not waiting for it.");
            Log.Info($"Updated to launcher {LauncherInfo.Version}.");
        }

        private void AdoptOldInstall(string folder)
        {
            var moved = false;
            foreach (var channel in new[] { LauncherChannel.Production, LauncherChannel.Development })
            {
                var installer = channel.Name == _channel.Name ? _installer : InstallerFor(channel);
                moved |= installer.Adopt(folder);
            }
            _adoptedFrom = folder;
            Log.Info(moved ? $"Moved the game in from {folder}." : $"Nothing to move from {folder}.");
        }

        // ---- Idle state -----------------------------------------------------------------------------------------

        /// <summary>The window at rest: what is installed, and whether the server has something newer.</summary>
        private void ShowIdle(string status = null, string detail = null)
        {
            var inspection = _installer.Inspect();
            var installed = inspection.Client;
            VersionText.Text = installed == null ? "Arcana (not installed)" : $"Arcana v{installed.Version} ({installed.Build})";
            UpdateProgress.Value = inspection.Health == InstallHealth.Ready ? 100 : 0;

            var updateAvailable = false;
            switch (inspection.Health)
            {
                case InstallHealth.NotInstalled:
                    SetStatus(status ?? "Install required", detail ?? Host);
                    SetPlay("Install", "download");
                    break;
                case InstallHealth.ExeMissing:
                    SetStatus(status ?? _platform.Text.ExeMissingStatus, detail ?? _platform.Text.ExeMissingDetail, Amber);
                    SetPlay("Repair", "download");
                    break;
                case InstallHealth.Damaged:
                    SetStatus(status ?? "Game files need repair", detail ?? "Some files are missing or changed. Click Repair.", Amber);
                    SetPlay("Repair", "download");
                    break;
                default:
                    updateAvailable = _served != null && !string.Equals(_served.Build, installed.Build, StringComparison.Ordinal);
                    if (updateAvailable)
                        SetStatus(status ?? "Update available", detail ?? $"Arcana v{_served.Version} is out. Play updates it first.");
                    else
                        SetStatus(status ?? "Ready to play", detail ?? Host, status == null ? Green : null);
                    SetPlay("Play", "smallplay");
                    break;
            }

            var hasFiles = inspection.Health != InstallHealth.NotInstalled;
            PlayButton.IsEnabled = true;
            OpenFolderButton.IsEnabled = true;
            VerifyButton.IsVisible = inspection.Health == InstallHealth.Ready;
            VerifyButton.IsEnabled = true;
            UninstallButton.IsVisible = hasFiles;
            UninstallButton.IsEnabled = true;
            UpdateButton.Content = updateAvailable ? "Update Available" : "Update";
            UpdateButton.IsEnabled = updateAvailable;
            BannerButton.IsEnabled = true;
            LiveButton.IsEnabled = true;
            DevelopmentButton.IsEnabled = true;
        }

        private void SetStatus(string status, string detail, IBrush statusBrush = null)
        {
            StatusText.Text = status;
            StatusText.Foreground = statusBrush ?? Cream;
            DetailText.Text = detail ?? "";
        }

        private void SetPlay(string label, string style)
        {
            PlayButton.Content = label;
            PlayButton.Classes.Set("download", style == "download");
            PlayButton.Classes.Set("smallplay", style == "smallplay");
        }

        // ---- Server poll ----------------------------------------------------------------------------------------

        /// <summary>
        /// Every 15 s while idle, and right after a switch: is the server up, how fast, and did its build change. An
        /// answer that comes back after the player switched servers belongs to the other server: it is dropped, and
        /// the new server is asked instead.
        /// </summary>
        private async Task PollAsync()
        {
            if (_busy) return;
            if (_polling)
            {
                _pollAgain = true;
                return;
            }
            _polling = true;
            try
            {
                do
                {
                    _pollAgain = false;
                    var installer = _installer;
                    var poll = await installer.PollAsync(_servedETag, CancellationToken.None);
                    if (!ReferenceEquals(installer, _installer))
                    {
                        _pollAgain = true;
                        continue;
                    }
                    // The server wants a code this launcher does not have (a saved Development pick on a fresh computer,
                    // a changed code): ask for it; a player who cancels goes back to Live.
                    if (poll.CodeNeeded && !_busy && !_unlocking && !_declinedCode)
                    {
                        bool unlocked;
                        _unlocking = true;
                        try
                        {
                            unlocked = await AskForCodeAsync(installer);
                        }
                        finally
                        {
                            _unlocking = false;
                        }
                        _pollAgain = true;
                        if (!ReferenceEquals(installer, _installer)) continue;
                        if (!unlocked)
                        {
                            _declinedCode = true;
                            if (_channel.Name != LauncherChannel.Production.Name) SwitchChannel(LauncherChannel.Production);
                        }
                        continue;
                    }
                    if (poll.Metadata != null)
                    {
                        if (_served == null || _served.Build != poll.Metadata.Build)
                            Log.Info($"Server {Host} serves build {poll.Metadata.Build} ({poll.Metadata.Version}).");
                        _served = poll.Metadata;
                        _servedETag = poll.ETag;
                    }
                    if (poll.Reached)
                    {
                        _pings.Add(poll.Milliseconds);
                        if (_pings.Count > 3) _pings.RemoveAt(0);
                    }
                    SetServerStatus(poll.Reached, poll.Reached ? Ping() : null);
                    if (!_busy) ShowIdle();
                }
                while (_pollAgain && !_busy);
            }
            finally
            {
                _polling = false;
            }
        }

        /// <summary>The median of the last three polls (the first also pays for the TLS handshake), or null before one.</summary>
        private long? Ping() => _pings.Count == 0 ? (long?)null : _pings.OrderBy(p => p).ElementAt(_pings.Count / 2);

        private void SetServerStatus(bool? online, long? ping)
        {
            ServerStatusDot.Fill = online == true ? Green : online == false ? Red : Grey;
            ServerStatusText.Text = online == true ? "Server: online" : online == false ? "Server: offline" : "Server: checking";
            LatencyText.Text = ping.HasValue ? $"Ping: {ping.Value} ms" : "Ping: -- ms";
        }

        // ---- Jobs -----------------------------------------------------------------------------------------------

        private void BeginJob(bool cancellable)
        {
            _busy = true;
            _work = new CancellationTokenSource();
            PlayButton.IsEnabled = false;
            OpenFolderButton.IsEnabled = false;
            VerifyButton.IsEnabled = false;
            UninstallButton.IsEnabled = false;
            BannerButton.IsEnabled = false;
            // No switching servers mid-job: an install of one must never finish into the other.
            LiveButton.IsEnabled = false;
            DevelopmentButton.IsEnabled = false;
            UpdateButton.Content = cancellable ? "Cancel" : "Update";
            UpdateButton.IsEnabled = cancellable;
            UpdateProgress.Value = 0;
        }

        private void EndJob()
        {
            _busy = false;
            _work?.Dispose();
            _work = null;
        }

        private async void Play_Click(object sender, RoutedEventArgs e) =>
            await RunAsync(launch: _installer.Inspect().Health == InstallHealth.Ready);

        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            if (_busy)
            {
                _work?.Cancel();
                UpdateButton.IsEnabled = false;
                return;
            }
            await RunAsync(launch: false);
        }

        /// <summary>Check the server, install or update or repair if needed, then start the game when asked.</summary>
        private async Task RunAsync(bool launch)
        {
            if (_busy) return;
            BeginJob(cancellable: true);
            var cancel = _work.Token;
            var finalStatus = (string)null;
            var finalDetail = (string)null;
            try
            {
                SetStatus("Checking for updates...", Host);
                var notes = new Progress<string>(note => DetailText.Text = note);
                _served = await _installer.FetchMetadataAsync(cancel, notes);
                SetServerStatus(true, Ping());

                var inspection = _installer.Inspect();
                var current = inspection.Health == InstallHealth.Ready &&
                              string.Equals(inspection.Client.Build, _served.Build, StringComparison.Ordinal);
                if (!current)
                {
                    if (inspection.Health == InstallHealth.ExeMissing && !await ConfirmRepairAfterQuarantineAsync())
                        return;
                    await WaitForGameToCloseAsync(cancel);
                    var verb = inspection.Health == InstallHealth.NotInstalled ? "Downloading" :
                        inspection.Health == InstallHealth.Ready ? "Updating" : "Repairing";
                    Log.Info($"{verb} Arcana: installed {inspection.Client?.Build ?? "nothing"} ({inspection.Health}" +
                             (inspection.Detail == null ? "" : ", " + inspection.Detail) + $"), server {_served.Build}.");
                    await InstallAsync(verb, cancel);
                }

                if (launch)
                {
                    await StartGameAsync();
                    return;
                }
                // null: ShowIdle's own green "Ready to play".
                finalStatus = current ? "Up to date" : null;
                finalDetail = current ? $"Arcana v{_served.Version} is the latest." : null;
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                Log.Info("Cancelled by the player.");
                finalStatus = "Update cancelled";
                finalDetail = "It picks up where it stopped next time.";
            }
            catch (LauncherException ex)
            {
                Log.Warn($"{ex.Title}: {ex.Message}", ex.InnerException);
                if (ex.Title.StartsWith("Can't reach", StringComparison.Ordinal)) SetServerStatus(false, null);
                finalStatus = ex.Title;
                await ShowErrorAsync(ex.Title, ex.Message);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Error("Install failed.", ex);
                finalStatus = "Install failed";
                await ShowErrorAsync("Install failed", "Arcana Launcher couldn't write the game files: " + ex.Message);
            }
            finally
            {
                if (_busy)
                {
                    EndJob();
                    if (!_closed) ShowIdle(finalStatus, finalDetail);
                }
            }
        }

        private async Task InstallAsync(string verb, CancellationToken cancel)
        {
            _speedClock.Restart();
            _speedBytes = 0;
            _speed = 0;
            SetStatus(verb + " Arcana", "");
            var progress = new Progress<InstallProgress>(p => ShowInstallProgress(verb, p));
            await _installer.InstallAsync(_served, progress, cancel);
            VersionText.Text = $"Arcana v{_served.Version} ({_served.Build})";
        }

        private void ShowInstallProgress(string verb, InstallProgress p)
        {
            UpdateProgress.Value = Math.Max(UpdateProgress.Value, p.Percent);
            switch (p.Stage)
            {
                case InstallStage.Downloading:
                    StatusText.Text = verb + " Arcana";
                    DetailText.Text = p.Download.Note ?? DownloadDetail(p.Download);
                    break;
                case InstallStage.Unpacking:
                    StatusText.Text = "Unpacking";
                    DetailText.Text = "";
                    break;
                case InstallStage.Checking:
                    StatusText.Text = "Checking files";
                    DetailText.Text = "";
                    break;
                case InstallStage.Finishing:
                    UpdateButton.IsEnabled = false;
                    StatusText.Text = "Finishing up";
                    DetailText.Text = "";
                    break;
            }
        }

        private string DownloadDetail(DownloadProgress d)
        {
            var seconds = _speedClock.Elapsed.TotalSeconds;
            if (seconds >= 1)
            {
                _speed = (d.Done - _speedBytes) / seconds;
                _speedBytes = d.Done;
                _speedClock.Restart();
            }
            var text = $"{Disk.Megabytes(d.Done).Replace(" MB", "")} of {Disk.Megabytes(d.Total)}";
            return _speed > 0 ? text + $", {_speed / (1024 * 1024):0.0} MB/s" : text;
        }

        private async Task WaitForGameToCloseAsync(CancellationToken cancel)
        {
            var logged = false;
            while (_installer.IsGameRunning())
            {
                if (!logged)
                {
                    Log.Info("Arcana is running from the install folder; the update waits for it to close.");
                    logged = true;
                }
                SetStatus("Waiting for Arcana to close", "The update starts when you close the game.");
                await Task.Delay(2000, cancel);
            }
        }

        private Task<bool> ConfirmRepairAfterQuarantineAsync()
        {
            Log.Warn("The game's executable is missing from the install; asking to repair.");
            return App.Dialogs.AskAsync(this, "Repair Arcana", _platform.Text.ExeMissingQuestion + LauncherInfo.SupportUrl + ".",
                Question.OkCancel);
        }

        private async Task StartGameAsync()
        {
            var installed = _installer.ReadInstalled();
            SetStatus("Starting Arcana...", "");
            try
            {
                using (var game = Process.Start(_platform.Game.StartInfo(installed.ExePath, _installer.InstallDir)))
                    Log.Info($"Started {installed.ExePath} build {installed.Build} (pid {game?.Id}).");
                Close();
            }
            catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is InvalidOperationException)
            {
                Log.Error("Could not start the game.", ex);
                await ShowErrorAsync("Could not start Arcana", $"{_platform.Text.OsName} couldn't start Arcana: " + ex.Message +
                    "\n\nIf your antivirus blocked it, allow Arcana and try again.");
            }
        }

        private async void Verify_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            BeginJob(cancellable: true);
            var cancel = _work.Token;
            string finalStatus = null, finalDetail = null;
            try
            {
                var inspection = _installer.Inspect();
                if (inspection.Client == null) return;
                SetStatus("Checking files", "");
                var bad = await _installer.VerifyAsync(inspection.Client, _served,
                    new Progress<double>(percent => UpdateProgress.Value = percent), cancel);
                if (bad != null && bad.Count == 0)
                {
                    Log.Info($"Verify: all {inspection.Client.Manifest?.Count ?? _served?.Manifest?.Count ?? 0} files match.");
                    finalStatus = "All files are OK";
                    finalDetail = "Every game file matches the release.";
                    return;
                }

                Log.Warn(bad == null
                    ? "Verify: this install has no file list (made by an older launcher); reinstalling to get one."
                    : $"Verify: {bad.Count} damaged: {string.Join(", ", bad.Take(10))}");
                _served = await _installer.FetchMetadataAsync(cancel, new Progress<string>(note => DetailText.Text = note));
                await WaitForGameToCloseAsync(cancel);
                await InstallAsync("Repairing", cancel);
                finalStatus = "Repaired";
                finalDetail = bad == null ? "The game files were replaced with a checked copy."
                    : $"{bad.Count} damaged file{(bad.Count == 1 ? " was" : "s were")} replaced.";
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                finalStatus = "Check cancelled";
            }
            catch (LauncherException ex)
            {
                Log.Warn($"{ex.Title}: {ex.Message}", ex.InnerException);
                finalStatus = ex.Title;
                await ShowErrorAsync(ex.Title, ex.Message);
            }
            finally
            {
                EndJob();
                if (!_closed) ShowIdle(finalStatus, finalDetail);
            }
        }

        private async void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            var remove = await App.Dialogs.AskAsync(this, "Uninstall Arcana",
                $"Remove the Arcana game files from this {_platform.Text.Computer}?\n\n" +
                "Arcana Launcher stays, so you can install the game again. " + _platform.Text.RemoveLauncherHint,
                Question.YesNo);
            if (!remove || _busy) return;

            try
            {
                _installer.Uninstall();
                ShowIdle("Game files removed", "Click Install to get Arcana again.");
            }
            catch (LauncherException ex)
            {
                Log.Warn($"{ex.Title}: {ex.Message}");
                await ShowErrorAsync(ex.Title, ex.Message);
            }
        }

        private void OpenFolder_Click(object sender, RoutedEventArgs e) =>
            OpenFolder(Directory.Exists(_installer.InstallDir) ? _installer.InstallDir : _platform.Paths.GameRoot);

        private void OpenLogs_Click(object sender, RoutedEventArgs e) => OpenFolder(_platform.Paths.LogsDir);

        private async void OpenFolder(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                Process.Start(_platform.OpenFolder(folder))?.Dispose();
            }
            catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is UnauthorizedAccessException)
            {
                Log.Warn($"Could not open {folder}.", ex);
                await ShowErrorAsync("Could not open the folder", ex.Message);
            }
        }

        private Task ShowErrorAsync(string title, string message) => App.Dialogs.WarnAsync(this, title, message);

        // ---- Launcher self-update -------------------------------------------------------------------------------

        /// <summary>True when the launcher is restarting into a new version (this window then closes).</summary>
        private async Task<bool> UpdateLauncherAsync()
        {
            if (_selfUpdate == null || _launcherUpdateFailed) return false;
            BeginJob(cancellable: false);
            try
            {
                var release = await _selfUpdate.CheckAsync(CancellationToken.None);
                if (release == null) return false;

                SetStatus("Updating Arcana Launcher", $"Version {release.Version}");
                _speedClock.Restart();
                _speedBytes = 0;
                _speed = 0;
                var staged = await _selfUpdate.DownloadAsync(release, new Progress<DownloadProgress>(p =>
                {
                    UpdateProgress.Value = 100 * p.Fraction;
                    DetailText.Text = p.Note ?? DownloadDetail(p);
                }), CancellationToken.None);
                return await RestartIntoAsync(staged, release);
            }
            catch (LauncherException ex)
            {
                // Not fatal: this version still plays. Next start tries again.
                Log.Warn($"Launcher update skipped: {ex.Message}", ex.InnerException);
                _launcherUpdateFailed = true;
                return false;
            }
            finally
            {
                if (_busy) EndJob();
                if (!_closed) ShowIdle();
            }
        }

        /// <summary>
        /// Swaps the new launcher in, starts it, and waits for it to say its window is up. If it doesn't, the old one goes
        /// back and this launcher carries on, so a broken release can't leave players without a launcher.
        /// </summary>
        private async Task<bool> RestartIntoAsync(string staged, LauncherRelease release)
        {
            SetStatus("Updating Arcana Launcher", "Starting the new version...");
            var up = await _selfUpdate.RestartIntoAsync(staged, release.Version, _channel.Arguments(),
                _instance.Release, () => _instance.Acquire(TimeSpan.FromSeconds(5)));
            if (up)
            {
                Close();
                return true;
            }
            _launcherUpdateFailed = true;
            await ShowErrorAsync("Launcher update failed",
                "Arcana Launcher couldn't start its new version, so it kept the one you have. You can still play.\n\n" +
                "The details are in the launcher log (Open logs).");
            return false;
        }

        // ---- Install banner -------------------------------------------------------------------------------------

        private void RefreshBanner()
        {
            var install = _platform.Install;
            if (_adoptedFrom != null && install.RunsFromInstall())
            {
                ShowBanner(BannerKind.Adopted, "Arcana Launcher is installed",
                    "It runs from its own folder now. You can delete the old copy.", "Show Old Copy", _adoptedFrom);
                return;
            }
            if (_options.ReleasesUrl == null)
            {
                ShowBanner(BannerKind.None, null, null, null, null);
                return;
            }
            var hint = install.MoveHint();
            if (hint != null)
            {
                ShowBanner(BannerKind.Move, hint.Title, hint.Text, hint.Button, hint.FolderToShow);
                return;
            }
            if (install.RunsFromInstall())
            {
                ShowBanner(BannerKind.None, null, null, null, null);
                return;
            }
            if (install.InstalledExecutable() != null)
                ShowBanner(BannerKind.OpenInstalled, $"Arcana Launcher is installed on this {_platform.Text.Computer}",
                    _platform.Text.InstalledCopyHint, "Open Installed", null);
            else if (install.CanInstallItself)
                ShowBanner(BannerKind.Install, "Install Arcana Launcher", _platform.Text.InstallOffer, "Install", null);
            else
                ShowBanner(BannerKind.None, null, null, null, null);
        }

        private void ShowBanner(BannerKind kind, string title, string text, string button, string folder)
        {
            _banner = kind;
            _bannerFolder = folder;
            Banner.IsVisible = kind != BannerKind.None;
            BannerTitle.Text = title ?? "";
            BannerText.Text = text ?? "";
            BannerButton.Content = button ?? "";
        }

        private async void Banner_Click(object sender, RoutedEventArgs e)
        {
            switch (_banner)
            {
                case BannerKind.Adopted:
                    OpenFolder(_bannerFolder);
                    ShowBanner(BannerKind.None, null, null, null, null);
                    break;
                case BannerKind.Move:
                    OpenFolder(_bannerFolder);
                    break;
                case BannerKind.OpenInstalled:
                    var installed = _platform.Install.InstalledExecutable();
                    if (installed != null)
                        await StartOtherLauncherAsync(new StartRequest(installed, _channel.Arguments()));
                    break;
                case BannerKind.Install:
                    await InstallLauncherAsync();
                    break;
            }
        }

        /// <summary>Installs the launcher (the platform's way), starts the installed one or the installer, and closes.</summary>
        private async Task InstallLauncherAsync()
        {
            if (_busy || _selfUpdate == null) return;
            BeginJob(cancellable: false);
            try
            {
                SetStatus("Installing Arcana Launcher", "");
                var start = await _platform.Install.InstallAsync(_selfUpdate, _channel.Arguments(),
                    new Progress<double>(percent => UpdateProgress.Value = percent), CancellationToken.None);
                await StartOtherLauncherAsync(start);
            }
            catch (LauncherException ex)
            {
                Log.Warn($"Installing the launcher failed: {ex.Message}", ex.InnerException);
                await ShowErrorAsync(ex.Title, ex.Message);
            }
            finally
            {
                if (_busy) EndJob();
                if (!_closed) ShowIdle();
            }
        }

        /// <summary>Starts another launcher or the installer after letting go of the one-launcher lock, then closes this one.</summary>
        private async Task StartOtherLauncherAsync(StartRequest request)
        {
            _instance.Release();
            try
            {
                var start = new ProcessStartInfo(request.Executable)
                {
                    UseShellExecute = false,
                    WorkingDirectory = Path.GetDirectoryName(request.Executable),
                };
                foreach (var argument in request.Arguments) start.ArgumentList.Add(argument);
                Process.Start(start)?.Dispose();
                Log.Info($"Started {request.Executable}; closing this launcher.");
                Close();
            }
            catch (Exception ex) when (ex is Win32Exception || ex is IOException || ex is InvalidOperationException)
            {
                Log.Error($"Could not start {request.Executable}.", ex);
                _instance.Acquire(TimeSpan.FromSeconds(5));
                await ShowErrorAsync("Could not start it", ex.Message);
            }
        }

        // ---- Window ---------------------------------------------------------------------------------------------

        /// <summary>A second launcher start lands here: show this window instead.</summary>
        internal void BringToFront()
        {
            if (_closed) return;
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
            Show();
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        private void Window_Closing(object sender, WindowClosingEventArgs e)
        {
            // The swap is a few renames; closing in the middle could leave the game folder half moved.
            if (_installer.IsSwapping)
            {
                e.Cancel = true;
                return;
            }
            _work?.Cancel();
            _pollTimer.Stop();
            _backgroundTimer.Stop();
        }

        private void FadeToNextBackground()
        {
            _backgroundIndex = (_backgroundIndex + 1) % Backgrounds.Length;
            var active = _isBackgroundAActive ? BackgroundImageA : BackgroundImageB;
            var incoming = _isBackgroundAActive ? BackgroundImageB : BackgroundImageA;
            // The incoming image has been invisible since the last fade: its old picture can go.
            var previous = incoming.Source as Bitmap;
            ShowBackground(incoming, LoadBackground(_backgroundIndex));
            previous?.Dispose();
            incoming.Opacity = 1;
            active.Opacity = 0;
            _isBackgroundAActive = !_isBackgroundAActive;
        }

        private static Bitmap LoadBackground(int index)
        {
            using (var stream = AssetLoader.Open(new Uri(Backgrounds[index])))
                return new Bitmap(stream);
        }

        /// <summary>
        /// Fills the window with <paramref name="picture"/>, centred and cropped (WPF's UniformToFill), at the whole-pixel
        /// size and offset WPF's layout rounding gave it. The pixel art then samples the same source pixels as the WPF
        /// launcher did (measured: 0 differing pixels on Title_Screen_0), not columns shifted by a fraction.
        /// </summary>
        private void ShowBackground(Image image, Bitmap picture)
        {
            var scale = Math.Max(Root.Width / picture.Size.Width, Root.Height / picture.Size.Height);
            var width = Math.Round(picture.Size.Width * scale);
            var height = Math.Round(picture.Size.Height * scale);
            image.Width = width;
            image.Height = height;
            image.Margin = new Thickness(Math.Round((Root.Width - width) / 2), Math.Round((Root.Height - height) / 2), 0, 0);
            image.Source = picture;
        }

#if DEBUG
        // ---- Preview states (debug builds only): --preview <state> ---------------------------------------------

        private void Preview(string state)
        {

            VersionText.Text = "Arcana v9.1.3 (b46063466648)";
            SetServerStatus(true, 41);
            switch (state)
            {
                case "install":
                    VersionText.Text = "Arcana (not installed)";
                    SetStatus("Install required", "app.tidansrealm.com");
                    SetPlay("Install", "download");
                    VerifyButton.IsVisible = UninstallButton.IsVisible = false;
                    UpdateButton.IsEnabled = false;
                    break;
                case "ready":
                    SetStatus("Ready to play", "app.tidansrealm.com", Green);
                    UpdateProgress.Value = 100;
                    SetPlay("Play", "smallplay");
                    UpdateButton.IsEnabled = false;
                    break;
                case "update":
                    SetStatus("Update available", "Arcana v9.1.4 is out. Play updates it first.");
                    UpdateProgress.Value = 100;
                    SetPlay("Play", "smallplay");
                    UpdateButton.Content = "Update Available";
                    break;
                case "downloading":
                    BeginJob(true);
                    SetStatus("Updating Arcana", "9.4 of 17.6 MB, 3.2 MB/s");
                    UpdateProgress.Value = 45;
                    SetPlay("Play", "smallplay");
                    break;
                case "retrying":
                    BeginJob(true);
                    SetStatus("Updating Arcana", "Server busy. Trying again in 5 s.");
                    UpdateProgress.Value = 30;
                    SetPlay("Play", "smallplay");
                    break;
                case "waiting":
                    BeginJob(true);
                    SetStatus("Waiting for Arcana to close", "The update starts when you close the game.");
                    SetPlay("Play", "smallplay");
                    break;
                case "missing":
                    SetStatus(_platform.Text.ExeMissingStatus, _platform.Text.ExeMissingDetail, Amber);
                    SetPlay("Repair", "download");
                    VerifyButton.IsVisible = false;
                    UpdateButton.IsEnabled = false;
                    break;
                case "launcher-update":
                    BeginJob(false);
                    SetStatus("Updating Arcana Launcher", "31.2 of 63.4 MB, 6.0 MB/s");
                    UpdateProgress.Value = 49;
                    SetPlay("Play", "smallplay");
                    break;
                case "banner-install":
                    SetStatus("Ready to play", "app.tidansrealm.com", Green);
                    UpdateProgress.Value = 100;
                    SetPlay("Play", "smallplay");
                    UpdateButton.IsEnabled = false;
                    ShowBanner(BannerKind.Install, "Install Arcana Launcher", _platform.Text.InstallOffer, "Install", null);
                    break;
                case "banner-adopted":
                    SetStatus("Ready to play", "app.tidansrealm.com", Green);
                    UpdateProgress.Value = 100;
                    SetPlay("Play", "smallplay");
                    UpdateButton.IsEnabled = false;
                    ShowBanner(BannerKind.Adopted, "Arcana Launcher is installed",
                        "It runs from its own folder now. You can delete the old copy.", "Show Old Copy", null);
                    break;
                case "banner-move":
                    SetStatus("Ready to play", "app.tidansrealm.com", Green);
                    UpdateProgress.Value = 100;
                    SetPlay("Play", "smallplay");
                    UpdateButton.IsEnabled = false;
                    ShowBanner(BannerKind.Move, MacSelfInstall.Hint.Title, MacSelfInstall.Hint.Text, MacSelfInstall.Hint.Button, null);
                    break;
                case "banner-installed":
                    SetStatus("Ready to play", "app.tidansrealm.com", Green);
                    UpdateProgress.Value = 100;
                    SetPlay("Play", "smallplay");
                    UpdateButton.IsEnabled = false;
                    ShowBanner(BannerKind.OpenInstalled, $"Arcana Launcher is installed on this {_platform.Text.Computer}",
                        _platform.Text.InstalledCopyHint, "Open Installed", null);
                    break;
                case "code":
                case "code-wrong":
                    SetStatus("Ready to play", "app.tidansrealm.com", Green);
                    UpdateProgress.Value = 100;
                    SetPlay("Play", "smallplay");
                    UpdateButton.IsEnabled = false;
                    ShowCodeError(state == "code-wrong" ? WrongCodeText : null);
                    CodeOverlay.IsVisible = true;
                    if (state == "code-wrong")
                    {
                        CodeBox.Text = "example";
                        CodeBox.CaretIndex = 0;
                    }
                    CodeBox.Focus();
                    break;
                case "verified":
                    SetStatus("All files are OK", "Every game file matches the release.");
                    UpdateProgress.Value = 100;
                    SetPlay("Play", "smallplay");
                    UpdateButton.IsEnabled = false;
                    break;
            }
        }
#endif
    }
}
