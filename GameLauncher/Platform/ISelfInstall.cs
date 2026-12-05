using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace GameLauncher.Platform
{
    /// <summary>What to start once this launcher lets go: an installer, or the installed launcher.</summary>
    internal sealed class StartRequest
    {
        public StartRequest(string executable, IReadOnlyList<string> arguments)
        {
            Executable = executable;
            Arguments = arguments;
        }

        public string Executable { get; }
        public IReadOnlyList<string> Arguments { get; }
    }

    /// <summary>A note the window shows instead of an install offer, with the button that acts on it.</summary>
    internal sealed class MoveHint
    {
        public MoveHint(string title, string text, string button, string folderToShow)
        {
            Title = title;
            Text = text;
            Button = button;
            FolderToShow = folderToShow;
        }

        public string Title { get; }
        public string Text { get; }
        public string Button { get; }
        public string FolderToShow { get; }
    }

    /// <summary>
    /// How a launcher run from somewhere other than its install becomes an installed one (Strategy):
    ///   Windows  downloads ArcanaLauncherSetup.exe and runs it quietly; the installed launcher adopts the old game folder
    ///   Linux    copies itself into its data folder and adds an applications menu entry and icon
    ///   macOS    nothing to install (the disk image holds the app and an Applications link); a copy that cannot
    ///            update where it runs asks to be moved to Applications
    /// </summary>
    internal interface ISelfInstall
    {
        /// <summary>The installed launcher's executable, or null when none is installed.</summary>
        string InstalledExecutable();

        /// <summary>True when this process is the installed copy.</summary>
        bool RunsFromInstall();

        /// <summary>Whether a copy run from elsewhere can offer to install itself.</summary>
        bool CanInstallItself { get; }

        /// <summary>
        /// Installs this launcher; returns what to start once this one lets go (it then closes).
        /// <paramref name="launcherArguments"/> are what a launcher started from here gets (the channel).
        /// </summary>
        Task<StartRequest> InstallAsync(LauncherSelfUpdate updates, IReadOnlyList<string> launcherArguments,
            IProgress<double> progress, CancellationToken cancel);

        /// <summary>The note to show when this copy cannot update itself where it runs, or null.</summary>
        MoveHint MoveHint();

        /// <summary>Tells the OS which version is installed (the Apps list on Windows); nothing elsewhere.</summary>
        void RecordInstalledVersion();
    }
}
