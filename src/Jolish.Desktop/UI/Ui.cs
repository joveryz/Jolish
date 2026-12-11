using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Jolish.Core;

namespace Jolish.Desktop.UI;

/// <summary>Small themed building blocks for code-built UI.</summary>
internal static class Ui
{
    /// <summary>Binds a property to a theme resource so it follows light/dark switches.</summary>
    public static T Res<T>(this T element, AvaloniaProperty property, string key) where T : StyledElement
    {
        element.Bind(property, element.GetResourceObservable(key));
        return element;
    }

    public static TextBlock Muted(string text, double? fontSize = null)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }.Res(TextBlock.ForegroundProperty, "Jolish.Muted");
        if (fontSize is { } size)
        {
            block.FontSize = size;
        }

        return block;
    }

    public static Border Badge(string text) =>
        new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text, FontSize = 12 }.Res(TextBlock.ForegroundProperty, "Jolish.BadgeText"),
        }.Res(Border.BackgroundProperty, "Jolish.BadgeBackground");

    public static Run ColoredRun(string text, string foregroundKey, string? backgroundKey = null)
    {
        var run = new Run(text).Res(TextElement.ForegroundProperty, foregroundKey);
        if (backgroundKey is not null)
        {
            run.Res(TextElement.BackgroundProperty, backgroundKey);
        }

        return run;
    }

    /// <summary>"❌ original → ✅ corrected" (or just "✅ corrected"), with the inserted words of the correction highlighted.</summary>
    public static SelectableTextBlock Correction(string original, string corrected, double fontSize = 14, bool showOriginal = true)
    {
        var block = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, FontSize = fontSize, Inlines = [] }
            .Res(TextBlock.ForegroundProperty, "Jolish.Text");
        if (showOriginal)
        {
            block.Inlines!.Add(ColoredRun("❌ " + original, "Jolish.DeleteText"));
            block.Inlines.Add(new Run("  →  "));
        }

        block.Inlines!.Add(new Run("✅ "));
        foreach (var part in WordDiff.Compute(original, corrected).Where(p => p.Op != DiffOp.Delete))
        {
            if (part.Op == DiffOp.Insert)
            {
                var run = ColoredRun(part.Text, "Jolish.InsertText", "Jolish.InsertBackground");
                run.FontWeight = FontWeight.SemiBold;
                block.Inlines.Add(run);
            }
            else
            {
                block.Inlines.Add(new Run(part.Text));
            }
        }

        return block;
    }

    public static Button CopyButton(Func<string> getText)
    {
        var button = new Button { Content = "📋", Classes = { "flat" } };
        ToolTip.SetTip(button, "Copy");
        button.Click += async (_, _) =>
        {
            if (TopLevel.GetTopLevel(button)?.Clipboard is { } clipboard)
            {
                await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, getText());
                button.Content = "✓";
                await Task.Delay(1000);
                button.Content = "📋";
            }
        };
        return button;
    }

    public static StackPanel Section(string title, Control? content = null, Control? trailing = null)
    {
        var header = new DockPanel { Margin = new Thickness(0, 12, 0, 4) };
        if (trailing is not null)
        {
            DockPanel.SetDock(trailing, Dock.Right);
            header.Children.Add(trailing);
        }

        header.Children.Add(new TextBlock { Text = title, Classes = { "section" } });
        var panel = new StackPanel { Children = { header } };
        if (content is not null)
        {
            panel.Children.Add(content);
        }

        return panel;
    }
}
