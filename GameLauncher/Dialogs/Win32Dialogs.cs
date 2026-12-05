using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Threading.Tasks;
using Avalonia.Controls;

namespace GameLauncher.Dialogs
{
    /// <summary>
    /// Windows' own message box with the flags WPF's MessageBox.Show passed, so a player sees the same boxes as before.
    /// It runs its own message loop until closed, owned by the launcher window.
    /// </summary>
    [SupportedOSPlatform("windows")]
    internal sealed class Win32Dialogs : IDialogs
    {
        private const uint Ok = 0x0;
        private const uint OkCancel = 0x1;
        private const uint YesNo = 0x4;
        private const uint IconQuestion = 0x20;
        private const uint IconWarning = 0x30;
        private const uint DefaultButton2 = 0x100;
        private const int IdOk = 1;
        private const int IdYes = 6;

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);

        public Task WarnAsync(Window owner, string title, string message)
        {
            Show(owner, title, message, Ok | IconWarning);
            return Task.CompletedTask;
        }

        public Task<bool> AskAsync(Window owner, string title, string message, Question question)
        {
            var answer = question == Question.OkCancel
                ? Show(owner, title, message, OkCancel | IconWarning) == IdOk
                : Show(owner, title, message, YesNo | IconQuestion | DefaultButton2) == IdYes;
            return Task.FromResult(answer);
        }

        private static int Show(Window owner, string title, string message, uint type)
        {
            var result = MessageBoxW(owner?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero, message, title, type);
            if (result == 0)
                Log.Error($"Windows could not show the message box \"{title}\" (error {Marshal.GetLastWin32Error()}): {message}");
            return result;
        }
    }
}
