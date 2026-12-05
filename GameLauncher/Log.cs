using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;

namespace GameLauncher
{
    /// <summary>
    /// The launcher's log: launcher.log in the launcher's logs folder (Platform/LauncherPaths.cs), rolled at 1 MB with two
    /// older files kept (launcher.1.log, launcher.2.log). One line per step, so a player's "it won't update" comes with
    /// what happened. The user name and home folders are replaced (<see cref="LogScrubbing"/>), the way the game's own
    /// log does it (ClientLog.scrubWith). Logging never throws: a log that can't be written must not stop the launcher.
    /// </summary>
    internal static class Log
    {
        public const string FileName = "launcher.log";
        public const long MaxBytes = 1024 * 1024;
        public const int Kept = 3;

        private static readonly object Gate = new object();
        private static string _path;
        private static LogScrubbing _scrubbing = LogScrubbing.None;

        public static string Directory { get; private set; }

        public static void Init(string directory, LogScrubbing scrubbing = null)
        {
            lock (Gate)
            {
                _scrubbing = scrubbing ?? LogScrubbing.None;
                try
                {
                    System.IO.Directory.CreateDirectory(directory);
                    Directory = directory;
                    _path = Path.Combine(directory, FileName);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    _path = null;
                }
            }
        }

        public static void Info(string message) => Write("INFO ", message, null);
        public static void Warn(string message, Exception ex = null) => Write("WARN ", message, ex);
        public static void Error(string message, Exception ex = null) => Write("ERROR", message, ex);

        private static void Write(string level, string message, Exception ex)
        {
            var line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " " + level + " " + message;
            if (ex != null)
                line += level == "ERROR" ? Environment.NewLine + ex : " (" + ex.GetType().Name + ": " + ex.Message + ")";
            lock (Gate)
            {
                if (_path == null) return;
                line = _scrubbing.Apply(line);
                try
                {
                    Roll();
                    File.AppendAllText(_path, line + Environment.NewLine);
                }
                catch (Exception writeFailure) when (writeFailure is IOException || writeFailure is UnauthorizedAccessException)
                {
                }
            }
        }

        // launcher.log -> launcher.1.log -> launcher.2.log -> gone.
        private static void Roll()
        {
            var info = new FileInfo(_path);
            if (!info.Exists || info.Length < MaxBytes) return;
            for (var i = Kept - 1; i >= 1; i--)
            {
                var older = Rolled(i);
                if (i == Kept - 1) File.Delete(older);
                var newer = i == 1 ? _path : Rolled(i - 1);
                if (File.Exists(newer)) File.Move(newer, older, overwrite: true);
            }
        }

        private static string Rolled(int index) =>
            Path.Combine(Directory, Path.GetFileNameWithoutExtension(FileName) + "." + index + Path.GetExtension(FileName));
    }

    /// <summary>
    /// What the log replaces before a line is written: folders that hold the user name (either slash, any case) by a
    /// token, then the user name itself as a word. Windows uses %LOCALAPPDATA%, %USERPROFILE% and %USERNAME% as since
    /// 1.0.10; macOS and Linux use ~ and $USER.
    /// </summary>
    internal sealed class LogScrubbing
    {
        public static readonly LogScrubbing None = new LogScrubbing(Array.Empty<(string, string)>(), null, null);

        private readonly IReadOnlyList<(string Folder, string Token)> _folders;
        private readonly string _userName;
        private readonly string _userToken;

        /// <param name="folders">Replaced in order: put a folder before the folder it sits in.</param>
        public LogScrubbing(IReadOnlyList<(string Folder, string Token)> folders, string userName, string userToken)
        {
            _folders = folders;
            _userName = userName;
            _userToken = userToken;
        }

        /// <summary>LocalAppData goes first because it sits inside the profile.</summary>
        public static LogScrubbing Windows(string localAppData, string userProfile, string userName) =>
            new LogScrubbing(new[] { (localAppData, "%LOCALAPPDATA%"), (userProfile, "%USERPROFILE%") }, userName, "%USERNAME%");

        public static LogScrubbing Unix(string home, string userName) =>
            new LogScrubbing(new[] { (home, "~") }, userName, "$USER");

        /// <summary>A folder or a name under 3 letters would match ordinary words, so it is left alone.</summary>
        public string Apply(string text)
        {
            if (string.IsNullOrEmpty(text)) return text;
            foreach (var (folder, token) in _folders)
            {
                if (string.IsNullOrEmpty(folder) || folder.Length < 3) continue;
                foreach (var form in new[] { folder, folder.Replace('\\', '/') })
                    text = Regex.Replace(text, Regex.Escape(form), token.Replace("$", "$$"), RegexOptions.IgnoreCase);
            }
            if (!string.IsNullOrEmpty(_userName) && _userName.Length >= 3)
                text = Regex.Replace(text, "(?<![A-Za-z0-9])" + Regex.Escape(_userName) + "(?![A-Za-z0-9])",
                    _userToken.Replace("$", "$$"), RegexOptions.IgnoreCase);
            return text;
        }
    }
}
