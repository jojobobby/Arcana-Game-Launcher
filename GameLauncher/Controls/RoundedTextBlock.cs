using System;
using Avalonia;
using Avalonia.Controls;

namespace GameLauncher.Controls
{
    /// <summary>
    /// Text measured to the nearest whole pixel, as the launcher's WPF window measured it. Avalonia rounds text sizes up,
    /// which puts a centred label, or a line under a 13 px title, one pixel away from where it always was.
    /// </summary>
    public sealed class RoundedTextBlock : TextBlock
    {
        protected override Type StyleKeyOverride => typeof(TextBlock);

        protected override Size MeasureOverride(Size availableSize)
        {
            var size = base.MeasureOverride(availableSize);
            return new Size(Math.Round(size.Width), Math.Round(size.Height));
        }
    }
}
