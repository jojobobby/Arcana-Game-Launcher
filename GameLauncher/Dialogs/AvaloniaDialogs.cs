using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace GameLauncher.Dialogs
{
    /// <summary>
    /// macOS and Linux: a small modal window in the launcher's look (the banner's colours and buttons, LauncherStyles.axaml),
    /// since their system dialogs differ from one desktop to the next. Escape and the close button answer Cancel or No.
    /// </summary>
    internal sealed class AvaloniaDialogs : IDialogs
    {
        public Task WarnAsync(Window owner, string title, string message) => ShowAsync(owner, title, message, null, "OK", false);

        public Task<bool> AskAsync(Window owner, string title, string message, Question question) =>
            question == Question.OkCancel
                ? ShowAsync(owner, title, message, "Cancel", "OK", false)
                : ShowAsync(owner, title, message, "No", "Yes", true);

        private static async Task<bool> ShowAsync(Window owner, string title, string message, string cancelText, string okText,
            bool cancelIsDefault)
        {
            var dialog = new Window
            {
                Title = title,
                Width = 420,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                CanMaximize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                Background = new SolidColorBrush(Color.Parse("#0b1822")),
                Icon = owner?.Icon,
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Avalonia.Thickness(0, 14, 0, 0) };
            var ok = new Button { Content = okText, IsDefault = !cancelIsDefault, IsCancel = cancelText == null };
            ok.Classes.Add("download");
            var answer = false;
            ok.Click += (sender, e) =>
            {
                answer = true;
                dialog.Close();
            };
            if (cancelText != null)
            {
                var cancel = new Button { Content = cancelText, IsDefault = cancelIsDefault, IsCancel = true, Margin = new Avalonia.Thickness(0, 0, 8, 0) };
                cancel.Classes.Add("secondary");
                cancel.Click += (sender, e) => dialog.Close();
                buttons.Children.Add(cancel);
                dialog.Opened += (sender, e) => (cancelIsDefault ? cancel : ok).Focus();
            }
            else
            {
                dialog.Opened += (sender, e) => ok.Focus();
            }
            buttons.Children.Add(ok);
            dialog.Content = new StackPanel
            {
                Margin = new Avalonia.Thickness(18, 14),
                Children =
                {
                    new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = new SolidColorBrush(Color.Parse("#fff8e8")) },
                    new TextBlock { Text = message, FontSize = 12, Foreground = new SolidColorBrush(Color.Parse("#b9d7df")), TextWrapping = TextWrapping.Wrap, Margin = new Avalonia.Thickness(0, 6, 0, 0) },
                    buttons,
                },
            };

            if (owner != null && owner.IsVisible)
            {
                await dialog.ShowDialog(owner);
                return answer;
            }
            // Before the launcher window is up there is nothing to be modal to.
            var closed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            dialog.Closed += (sender, e) => closed.TrySetResult(true);
            dialog.Show();
            await closed.Task;
            return answer;
        }
    }
}
