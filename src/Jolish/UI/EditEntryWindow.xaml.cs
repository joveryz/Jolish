using System.Windows;
using Jolish.Core;

namespace Jolish.UI;

/// <summary>Edits the hand-editable fields of one review entry; the store re-renders review.md.</summary>
public partial class EditEntryWindow : Window
{
    private readonly ReviewEntry _entry;

    internal EditEntryWindow(ReviewEntry entry, IReadOnlyList<string> scenarioTags)
    {
        InitializeComponent();
        _entry = entry;

        var first = entry.Examples.FirstOrDefault() ?? new ReviewExample("", "");
        SummaryText.Text = entry.Type == IssueTypes.Sentence ? first.Corrected : $"❌ {first.Original}  →  ✅ {first.Corrected}";

        var isGrammar = entry.Type == IssueTypes.Grammar;
        // Grammar categories are a fixed list; scenario tags are free text with existing ones offered.
        TagBox.IsEditable = !isGrammar;
        TagBox.ItemsSource = isGrammar ? Prompts.GrammarTags : scenarioTags;
        if (isGrammar)
        {
            TagBox.SelectedItem = entry.Tag;
        }
        else
        {
            TagBox.Text = entry.Tag;
        }

        TagZhPanel.Visibility = isGrammar ? Visibility.Collapsed : Visibility.Visible;
        TagZhBox.Text = entry.TagZh ?? "";
        ExplanationBox.Text = entry.Explanation;
        TranslationPanel.Visibility = entry.Type == IssueTypes.Sentence ? Visibility.Visible : Visibility.Collapsed;
        TranslationBox.Text = entry.Translation ?? "";
    }

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        var tag = (TagBox.IsEditable ? TagBox.Text : TagBox.SelectedItem as string)?.Trim();
        if (string.IsNullOrEmpty(tag))
        {
            ErrorText.Text = "The tag can't be empty.";
            return;
        }

        try
        {
            IsEnabled = false;
            await App.Current.Review.EditAsync(_entry.Id, tag, TagZhBox.Text, ExplanationBox.Text, TranslationBox.Text);
            DialogResult = true;
        }
        catch (Exception ex)
        {
            Log.Error("Editing a review entry failed", ex);
            ErrorText.Text = $"Could not save: {ex.Message}";
            IsEnabled = true;
        }
    }
}
