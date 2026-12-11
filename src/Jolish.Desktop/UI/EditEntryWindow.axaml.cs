using Avalonia.Controls;
using Avalonia.Interactivity;
using Jolish.Core;

namespace Jolish.Desktop.UI;

/// <summary>Edits the hand-editable fields of one review entry; the store re-renders review.md.</summary>
public partial class EditEntryWindow : Window
{
    private readonly ReviewEntry? _entry;
    private readonly bool _isGrammar;

    // For the XAML loader / previewer.
    public EditEntryWindow()
    {
        InitializeComponent();
    }

    internal EditEntryWindow(ReviewEntry entry, IReadOnlyList<string> scenarioTags) : this()
    {
        _entry = entry;
        _isGrammar = entry.Type == IssueTypes.Grammar;

        var first = entry.Examples.FirstOrDefault() ?? new ReviewExample("", "");
        SummaryText.Text = entry.Type == IssueTypes.Sentence ? first.Corrected : $"❌ {first.Original}  →  ✅ {first.Corrected}";

        // Grammar categories are a fixed list; scenario tags are free text with existing ones offered.
        GrammarTagBox.IsVisible = _isGrammar;
        ScenarioTagBox.IsVisible = !_isGrammar;
        GrammarTagBox.ItemsSource = Prompts.GrammarTags;
        GrammarTagBox.SelectedItem = Prompts.GrammarTags.FirstOrDefault(t => t == entry.Tag) ?? Prompts.OtherGrammarTag;
        ScenarioTagBox.ItemsSource = scenarioTags;
        ScenarioTagBox.Text = entry.Tag;

        TagZhPanel.IsVisible = !_isGrammar;
        TagZhBox.Text = entry.TagZh ?? "";
        ExplanationBox.Text = entry.Explanation;
        TranslationPanel.IsVisible = entry.Type == IssueTypes.Sentence;
        TranslationBox.Text = entry.Translation ?? "";
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();

    private async void Save_Click(object? sender, RoutedEventArgs e)
    {
        if (_entry is null)
        {
            return;
        }

        var tag = (_isGrammar ? GrammarTagBox.SelectedItem as string : ScenarioTagBox.Text)?.Trim();
        if (string.IsNullOrEmpty(tag))
        {
            ErrorText.Text = "The tag can't be empty.";
            return;
        }

        try
        {
            IsEnabled = false;
            await App.Current.Review.EditAsync(_entry.Id, tag, TagZhBox.Text, ExplanationBox.Text ?? "", TranslationBox.Text);
            Close();
        }
        catch (Exception ex)
        {
            Log.Error("Editing a review entry failed", ex);
            ErrorText.Text = $"Could not save: {ex.Message}";
            IsEnabled = true;
        }
    }
}
