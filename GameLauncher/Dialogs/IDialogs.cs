using System.Threading.Tasks;
using Avalonia.Controls;

namespace GameLauncher.Dialogs
{
    /// <summary>The two questions the launcher asks: OK or Cancel after a warning, and Yes or No (No first).</summary>
    internal enum Question { OkCancel, YesNo }

    /// <summary>
    /// The launcher's message boxes (Strategy, picked once in App): Windows shows its own message box, exactly what the
    /// launcher has always shown there; macOS and Linux get a small window in the launcher's own look.
    /// </summary>
    internal interface IDialogs
    {
        /// <summary>A warning with an OK button.</summary>
        Task WarnAsync(Window owner, string title, string message);

        /// <summary>True for OK or Yes. OkCancel is a warning with OK first; YesNo is a question with No first.</summary>
        Task<bool> AskAsync(Window owner, string title, string message, Question question);
    }
}
