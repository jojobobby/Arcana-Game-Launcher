using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Media;
using GameLauncher.Platform;

namespace GameLauncher
{
    /// <summary>
    /// Start-up: the platform, the log, the crash handlers, one launcher per session, then the window. Every failure that
    /// reaches here is written to the log before the player sees anything. The one-launcher lock is taken before Avalonia
    /// starts, so a second start never opens a window: it wakes the first and exits.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            var platform = LauncherPlatform.Current;
            Log.Init(platform.Paths.LogsDir, platform.LogScrubbing);
            AppDomain.CurrentDomain.UnhandledException += (sender, e) =>
                Log.Error("Unhandled error; the launcher is closing.", e.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (sender, e) =>
            {
                Log.Warn("A background task failed and nothing was waiting for it.", e.Exception);
                e.SetObserved();
            };

            var settings = LauncherSettings.Load(platform.Paths.SettingsFile, platform.Secrets);
            var options = LaunchOptions.Parse(args, Environment.GetEnvironmentVariable, LauncherInfo.IsReleaseBuild, settings.Channel);
            Log.Info($"{LauncherInfo.Name} {LauncherInfo.Version}{(LauncherInfo.IsReleaseBuild ? "" : " (local build)")} " +
                     $"from {LauncherInfo.ExeDir} on {RuntimeInformation.OSDescription} ({platform.Name}, " +
                     $"{RuntimeInformation.ProcessArchitecture}); channel {options.Channel.Name} ({options.ChannelSource}) " +
                     $"({options.Channel.ServerUrl}); installed copy: {platform.Install.RunsFromInstall()}; " +
                     $"updates from: {options.ReleasesUrl ?? "nowhere (local build)"}");

            var instance = new InstanceLock(platform.Instance);
            var preview = false;
#if DEBUG
            preview = options.Preview != null;
#endif
            if (!preview)
            {
                // A launcher that just updated itself waits for the old one to let go.
                if (!instance.Acquire(options.UpdatedFromPid > 0 ? TimeSpan.FromSeconds(15) : TimeSpan.Zero))
                {
                    Log.Info("Another Arcana Launcher is already open; showing that one.");
                    if (!platform.Instance.Signal(LauncherInfo.ShowEventName))
                        Log.Warn("The open launcher did not answer; it may still be starting or closing.");
                    return 0;
                }

                var installed = platform.Self.InstallPath;
                if (options.UpdatedFromPid > 0)
                    LauncherSelfUpdate.CleanUpAfterUpdate(installed, options.UpdatedFromPid);
                else
                    LauncherSelfUpdate.DeleteLeftovers(installed);
                platform.Install.RecordInstalledVersion();
            }

            try
            {
                return BuildAvaloniaApp(platform, options, settings, instance).StartWithClassicDesktopLifetime(args);
            }
            finally
            {
                Log.Info("Closing.");
                instance.Release();
            }
        }

        private static AppBuilder BuildAvaloniaApp(LauncherPlatform platform, LaunchOptions options, LauncherSettings settings,
            InstanceLock instance)
        {
            var builder = AppBuilder.Configure(() => new App(platform, options, settings, instance))
                .UsePlatformDetect()
                .LogToTrace();
            // Windows keeps Segoe UI, as the launcher always had. Elsewhere the system fonts differ from one desktop to the
            // next, so the launcher brings Inter and uses it everywhere.
            if (!OperatingSystem.IsWindows())
                builder = builder.WithInterFont()
                    .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" });
            return builder;
        }
    }
}
