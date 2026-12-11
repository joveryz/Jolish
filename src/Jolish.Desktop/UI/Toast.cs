using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Jolish.Desktop.UI;

/// <summary>
/// A small notification near the bottom-right of the primary screen. Avalonia has no tray balloon API,
/// so this stands in for the WPF app's balloon tips.
/// </summary>
internal sealed class Toast : Window
{
    private Toast(string message, bool isError)
    {
        WindowDecorations = WindowDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        CanResize = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowActivated = false;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Content = new Border
        {
            Margin = new Thickness(8),
            Padding = new Thickness(14, 10),
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            MaxWidth = 380,
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children =
                {
                    new TextBlock { Text = isError ? "⚠" : "🐈", VerticalAlignment = VerticalAlignment.Top },
                    new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, MaxWidth = 320 }.Res(TextBlock.ForegroundProperty, "Jolish.Text"),
                },
            },
        }.Res(Border.BackgroundProperty, "Jolish.Surface").Res(Border.BorderBrushProperty, isError ? "Jolish.Warning" : "Jolish.Hairline");
        PointerPressed += (_, _) => Close();
    }

    public static void Show(string message, bool isError = false)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var toast = new Toast(message, isError);
            toast.Opened += (_, _) =>
            {
                if (toast.Screens.Primary is { } screen)
                {
                    var area = screen.WorkingArea;
                    var size = PixelSize.FromSize(toast.ClientSize, screen.Scaling);
                    toast.Position = new PixelPoint(area.Right - size.Width - 16, area.Bottom - size.Height - 16);
                }
            };
            toast.Show();
            DispatcherTimer.RunOnce(toast.Close, TimeSpan.FromSeconds(isError ? 7 : 4));
        });
    }
}
