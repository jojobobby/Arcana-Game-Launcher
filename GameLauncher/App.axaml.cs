using System;
using System.Net.Http;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using GameLauncher.Dialogs;
using GameLauncher.Platform;

namespace GameLauncher
{
    /// <summary>The Avalonia application: the shared HTTP client, the message boxes, the error handler and the window.</summary>
    public partial class App : Application
    {
        private readonly LauncherPlatform _platform;
        private readonly LaunchOptions _options;
        private readonly LauncherSettings _settings;
        private readonly InstanceLock _instance;
        private bool _showingError;

        internal App(LauncherPlatform platform, LaunchOptions options, LauncherSettings settings, InstanceLock instance)
        {
            _platform = platform;
            _options = options;
            _settings = settings;
            _instance = instance;
        }

        /// <summary>The access codes sent with <see cref="Http"/>'s requests (the development server's).</summary>
        internal static AccessCodes Codes { get; private set; }

        /// <summary>
        /// One HttpClient for the whole launcher. No overall timeout: each request carries its own (RetryPolicy), and a
        /// download has a stall timer instead, so a slow connection is never cut off at a fixed time.
        /// </summary>
        internal static HttpClient Http { get; } = CreateHttp();

        /// <summary>Windows' own message boxes there; the launcher's own small window on macOS and Linux.</summary>
        internal static IDialogs Dialogs { get; } = OperatingSystem.IsWindows() ? new Win32Dialogs() : new AvaloniaDialogs();

        public override void Initialize() => AvaloniaXamlLoader.Load(this);

        public override void OnFrameworkInitializationCompleted()
        {
            Dispatcher.UIThread.UnhandledException += OnUnhandledUiError;
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                var window = new MainWindow(_platform, _options, _settings, _instance);
                desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
                desktop.MainWindow = window;
                _instance.ShowRequested += () => Dispatcher.UIThread.Post(window.BringToFront);
            }
            base.OnFrameworkInitializationCompleted();
        }

        // A bug in a click handler must not take the launcher down: log it, say so once, carry on.
        private async void OnUnhandledUiError(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Log.Error("Unexpected error in the launcher window.", e.Exception);
            e.Handled = true;
            if (_showingError) return;
            _showingError = true;
            try
            {
                var owner = (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;
                await Dialogs.WarnAsync(owner, LauncherInfo.Name,
                    "Something went wrong in Arcana Launcher: " + e.Exception.Message + "\n\n" +
                    "The details are in the launcher log (Open logs). If it keeps happening, send it to " + LauncherInfo.SupportUrl + ".");
            }
            finally
            {
                _showingError = false;
            }
        }

        private static HttpClient CreateHttp()
        {
            var handler = new SocketsHttpHandler
            {
                ConnectTimeout = TimeSpan.FromSeconds(15),
                PooledConnectionLifetime = TimeSpan.FromMinutes(5),
                // Byte ranges and hashes are of the bytes as stored: never ask for a compressed transfer.
                AutomaticDecompression = System.Net.DecompressionMethods.None,
            };
            Codes = new AccessCodes(handler);
            var http = new HttpClient(Codes) { Timeout = Timeout.InfiniteTimeSpan };
            http.DefaultRequestHeaders.UserAgent.ParseAdd(LauncherInfo.UserAgent);
            return http;
        }
    }
}
