using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using Jolish.Core;

namespace Jolish.UI;

/// <summary>Small themed building blocks shared by the popup and the Review window.</summary>
internal static class Ui
{
    public static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Muted");
        return block;
    }

    public static Border Badge(string text)
    {
        var label = new TextBlock { Text = text, FontSize = 12 };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.BadgeText");
        var badge = new Border
        {
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 1, 6, 1),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Child = label,
        };
        badge.SetResourceReference(Border.BackgroundProperty, "Jolish.BadgeBackground");
        return badge;
    }

    /// <summary>"❌ original → ✅ corrected" (or just "✅ corrected"), with the inserted words of the correction highlighted.</summary>
    public static TextBlock Correction(string original, string corrected, double fontSize = 14, bool showOriginal = true)
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = fontSize };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Text");
        if (showOriginal)
        {
            var wrong = new Run("❌ " + original);
            wrong.SetResourceReference(TextElement.ForegroundProperty, "Jolish.DeleteText");
            block.Inlines.Add(wrong);
            block.Inlines.Add(new Run("  →  "));
        }

        block.Inlines.Add(new Run("✅ "));
        foreach (var part in WordDiff.Compute(original, corrected).Where(p => p.Op != DiffOp.Delete))
        {
            var run = new Run(part.Text);
            if (part.Op == DiffOp.Insert)
            {
                run.FontWeight = FontWeights.SemiBold;
                run.SetResourceReference(TextElement.ForegroundProperty, "Jolish.InsertText");
                run.SetResourceReference(TextElement.BackgroundProperty, "Jolish.InsertBackground");
            }

            block.Inlines.Add(run);
        }

        return block;
    }
}
