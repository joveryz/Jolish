using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using Jolish.Core;
using static Jolish.UI.Ui;

namespace Jolish.UI;

/// <summary>Built-in review book: browse/filter/edit entries, and a simple flashcard pass.</summary>
public partial class ReviewWindow : Window
{
    private const double CardFontSize = 16;

    private sealed record Option<T>(string Label, T Value);

    private bool _loading = true;
    private List<ReviewEntry> _entries = [];
    private ReviewDeck? _deck;
    private bool _revealed;

    public ReviewWindow()
    {
        InitializeComponent();
        TypeBox.ItemsSource = new[]
        {
            new Option<ReviewTypeFilter>("All types", ReviewTypeFilter.All),
            new Option<ReviewTypeFilter>(ReviewLabels.Expressions, ReviewTypeFilter.Expressions),
            new Option<ReviewTypeFilter>(ReviewLabels.Sentences, ReviewTypeFilter.Sentences),
            new Option<ReviewTypeFilter>(ReviewLabels.Grammar, ReviewTypeFilter.Grammar),
        };
        TypeBox.SelectedIndex = 0;

        ReviewStore.Changed += OnStoreChanged;
        Closed += (_, _) => ReviewStore.Changed -= OnStoreChanged;
        PreviewKeyDown += OnPreviewKeyDown;

        _loading = false;
        Reload();
    }

    private ReviewTypeFilter SelectedType => (TypeBox.SelectedItem as Option<ReviewTypeFilter>)?.Value ?? ReviewTypeFilter.All;

    private string? SelectedTag => (TagBox.SelectedItem as Option<string?>)?.Value;

    private bool InFlashcards => FlashcardMode.IsChecked == true;

    private void OnStoreChanged() => Dispatcher.BeginInvoke(Reload);

    /// <summary>Reads the book again; keeps a running flashcard pass as is.</summary>
    private void Reload()
    {
        try
        {
            _entries = App.Current.Review.Load();
            ErrorText.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            Log.Error("Loading the review book failed", ex);
            _entries = [];
            ShowError(ex.Message);
        }

        var mastered = _entries.Count(e => e.Mastered);
        CountText.Text = $"{_entries.Count} items" + (mastered > 0 ? $" · {mastered} mastered" : "");
        RefreshTags();
        if (!InFlashcards)
        {
            RenderBrowse();
        }
    }

    private void RefreshTags()
    {
        var previous = SelectedTag;
        var options = new List<Option<string?>> { new("All tags", null) };
        options.AddRange(ReviewBook.Filter(_entries, SelectedType, null, null, includeMastered: true)
            .GroupBy(e => e.Tag)
            .Select(g => new Option<string?>(ReviewBook.TagLabel(g.First().Type, g.Key, g), g.Key))
            .OrderBy(o => o.Label, StringComparer.OrdinalIgnoreCase));

        _loading = true;
        TagBox.ItemsSource = options;
        TagBox.SelectedItem = options.FirstOrDefault(o => o.Value == previous) ?? options[0];
        _loading = false;
    }

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        if (ReferenceEquals(sender, TypeBox))
        {
            RefreshTags();
        }

        ApplyView();
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
        SearchHint.Visibility = SearchBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (!_loading)
        {
            ApplyView();
        }
    }

    private void Mode_Checked(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        BrowseView.Visibility = InFlashcards ? Visibility.Collapsed : Visibility.Visible;
        CardView.Visibility = InFlashcards ? Visibility.Visible : Visibility.Collapsed;
        // Flashcards never include mastered entries.
        ShowMasteredBox.IsEnabled = !InFlashcards;
        ApplyView();
    }

    private void ApplyView()
    {
        if (InFlashcards)
        {
            StartDeck();
        }
        else
        {
            RenderBrowse();
        }
    }

    private void OpenMarkdown_Click(object sender, RoutedEventArgs e) => App.Current.OpenReviewMarkdown();

    // ---------- Browse ----------

    private void RenderBrowse()
    {
        var offset = BrowseView.VerticalOffset;
        BrowseList.Children.Clear();
        var filtered = ReviewBook.Filter(_entries, SelectedType, SelectedTag, SearchBox.Text, ShowMasteredBox.IsChecked == true).ToList();
        if (filtered.Count == 0)
        {
            BrowseList.Children.Add(Muted(_entries.Count == 0
                ? "Nothing here yet. Select English you wrote, press the hotkey, keep the issues you want checked, then click \"Save\"."
                : "No items match the filters."));
            return;
        }

        foreach (var section in ReviewBook.Sections(filtered.Where(e => !e.Mastered)))
        {
            AddSectionHeading(section.Title);
            foreach (var group in section.Groups)
            {
                if (group.Label.Length > 0)
                {
                    BrowseList.Children.Add(new TextBlock
                    {
                        Text = $"{group.Label} ({group.Total}×)",
                        FontWeight = FontWeights.SemiBold,
                        Margin = new Thickness(0, 12, 0, 2),
                    });
                }

                foreach (var entry in group.Entries)
                {
                    BrowseList.Children.Add(EntryCard(entry, withTag: group.Label.Length == 0));
                }
            }
        }

        var mastered = filtered.Where(e => e.Mastered).OrderByDescending(e => e.LastSeen).ToList();
        if (mastered.Count > 0)
        {
            AddSectionHeading(ReviewLabels.Mastered);
            foreach (var entry in mastered)
            {
                BrowseList.Children.Add(EntryCard(entry, withTag: true));
            }
        }

        // Keep the reading position when the list is rebuilt after an edit.
        Dispatcher.BeginInvoke(() => BrowseView.ScrollToVerticalOffset(offset), DispatcherPriority.Loaded);
    }

    private void AddSectionHeading(string title) =>
        BrowseList.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 17,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, BrowseList.Children.Count == 0 ? 0 : 22, 0, 2),
        });

    private Border EntryCard(ReviewEntry entry, bool withTag)
    {
        var panel = new StackPanel();
        var badges = new WrapPanel();
        if (withTag)
        {
            badges.Children.Add(Badge(TagLabel(entry)));
        }

        if (entry.Mastered)
        {
            var badge = Badge("Mastered");
            badge.Margin = new Thickness(withTag ? 6 : 0, 0, 0, 0);
            badges.Children.Add(badge);
        }

        if (badges.Children.Count > 0)
        {
            badges.Margin = new Thickness(0, 0, 0, 4);
            panel.Children.Add(badges);
        }

        var first = entry.Examples.FirstOrDefault() ?? new ReviewExample("", "");
        var count = entry.Count > 1 ? $"  (×{entry.Count})" : "";
        if (entry.Type == IssueTypes.Sentence)
        {
            var sentence = new TextBlock { TextWrapping = TextWrapping.Wrap };
            sentence.Inlines.Add(new Run(first.Corrected) { FontWeight = FontWeights.SemiBold });
            sentence.Inlines.Add(MutedRun(count));
            panel.Children.Add(sentence);
            AddNote(panel, entry.Translation, 13);
            if (first.Original.Length > 0 && first.Original != first.Corrected)
            {
                AddNote(panel, "Original: " + first.Original, 12);
            }
        }
        else
        {
            var line = Correction(first.Original, first.Corrected);
            line.Inlines.Add(MutedRun(count));
            panel.Children.Add(line);
            AddNote(panel, entry.Explanation, 13);
            foreach (var more in entry.Examples.Skip(1))
            {
                AddNote(panel, $"Also: ❌ {more.Original} → ✅ {more.Corrected}", 12);
            }
        }

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 4, 0, 0) };
        actions.Children.Add(ActionButton(entry.Mastered ? "Unmark mastered" : "✓ Mastered",
            () => RunAsync(() => App.Current.Review.SetMasteredAsync(entry.Id, !entry.Mastered))));
        actions.Children.Add(ActionButton("Edit", () =>
        {
            new EditEntryWindow(entry, App.Current.Review.GetPolishContext().ScenarioTags) { Owner = this }.ShowDialog();
            return Task.CompletedTask;
        }));
        actions.Children.Add(ActionButton("Delete", () =>
            MessageBox.Show(this, "Delete this entry from the review book?", "Jolish", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes
                ? RunAsync(() => App.Current.Review.DeleteAsync(entry.Id))
                : Task.CompletedTask));
        panel.Children.Add(actions);

        // Right padding keeps the action buttons clear of the scrollbar.
        var card = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 8, 14, 6), Child = panel };
        card.SetResourceReference(Border.BorderBrushProperty, "Jolish.Hairline");
        return card;
    }

    private Button ActionButton(string text, Func<Task> action)
    {
        var button = new Button { Content = text, FontSize = 12, Style = (Style)FindResource("FlatButton"), Margin = new Thickness(4, 0, 0, 0) };
        button.SetResourceReference(ForegroundProperty, "Jolish.Muted");
        button.Click += async (_, _) => await action();
        return button;
    }

    // ---------- Flashcards ----------

    private void StartDeck()
    {
        _deck = new ReviewDeck(ReviewBook.Filter(_entries, SelectedType, SelectedTag, SearchBox.Text, includeMastered: false));
        _revealed = false;
        ShowCard();
    }

    private void ShowCard()
    {
        CardContent.Children.Clear();
        var deck = _deck!;
        ShowAnswerButton.Visibility = AgainButton.Visibility = GotItButton.Visibility =
            MasteredButton.Visibility = RestartButton.Visibility = Visibility.Collapsed;

        if (deck.Total == 0)
        {
            CardProgress.Text = "";
            CardContent.Children.Add(Muted("No cards to review: nothing matches the filters, or everything is mastered."));
            return;
        }

        if (deck.IsFinished)
        {
            CardProgress.Text = $"{deck.Total} / {deck.Total}";
            CardContent.Children.Add(new TextBlock { Text = "All done.", FontSize = CardFontSize, FontWeight = FontWeights.SemiBold });
            CardContent.Children.Add(Muted($"You went through {deck.Total} cards."));
            RestartButton.Visibility = Visibility.Visible;
            return;
        }

        CardProgress.Text = $"{deck.Done + 1} / {deck.Total}";
        var entry = deck.Current!;
        var first = entry.Examples.FirstOrDefault() ?? new ReviewExample("", "");
        var badge = Badge(TagLabel(entry));
        badge.Margin = new Thickness(0, 0, 0, 14);
        CardContent.Children.Add(badge);

        var isSentence = entry.Type == IssueTypes.Sentence;
        CardContent.Children.Add(Muted(isSentence ? "How would you say this in English?" : "What's a better way to say it?"));
        var front = new TextBlock
        {
            Text = isSentence ? entry.Translation ?? first.Original : "❌ " + first.Original,
            FontSize = CardFontSize,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 6, 0, 0),
        };
        front.SetResourceReference(TextBlock.ForegroundProperty, isSentence ? "Jolish.Text" : "Jolish.DeleteText");
        CardContent.Children.Add(front);

        if (!_revealed)
        {
            ShowAnswerButton.Visibility = Visibility.Visible;
            return;
        }

        var divider = new Border { Height = 1, Margin = new Thickness(0, 18, 0, 18) };
        divider.SetResourceReference(Border.BackgroundProperty, "Jolish.Hairline");
        CardContent.Children.Add(divider);
        if (isSentence)
        {
            CardContent.Children.Add(new TextBlock { Text = first.Corrected, FontSize = CardFontSize, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            AddNote(CardContent, "Original: " + first.Original, 13);
        }
        else
        {
            CardContent.Children.Add(Correction(first.Original, first.Corrected, CardFontSize, showOriginal: false));
            AddNote(CardContent, entry.Explanation, 14);
        }

        AgainButton.Visibility = GotItButton.Visibility = MasteredButton.Visibility = Visibility.Visible;
    }

    private void ShowAnswer_Click(object sender, RoutedEventArgs e) => Reveal();

    private void Reveal()
    {
        _revealed = true;
        ShowCard();
    }

    private void Again_Click(object sender, RoutedEventArgs e) => Next(() => _deck!.Again());

    private void GotIt_Click(object sender, RoutedEventArgs e) => Next(() => _deck!.Complete());

    private void CardMastered_Click(object sender, RoutedEventArgs e)
    {
        var id = _deck?.Current?.Id;
        Next(() => _deck!.Complete());
        if (id is not null)
        {
            _ = RunAsync(() => App.Current.Review.SetMasteredAsync(id, true));
        }
    }

    private void Restart_Click(object sender, RoutedEventArgs e) => StartDeck();

    private void Next(Action move)
    {
        if (_deck is null || _deck.IsFinished)
        {
            return;
        }

        move();
        _revealed = false;
        ShowCard();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            return;
        }

        if (!InFlashcards || _deck is null || e.OriginalSource is TextBox || _deck.IsFinished || _deck.Total == 0)
        {
            return;
        }

        if (!_revealed && e.Key is Key.Space or Key.Enter)
        {
            Reveal();
            e.Handled = true;
        }
        else if (_revealed)
        {
            switch (e.Key)
            {
                case Key.D1 or Key.NumPad1: Again_Click(this, e); e.Handled = true; break;
                case Key.D2 or Key.NumPad2: GotIt_Click(this, e); e.Handled = true; break;
                case Key.D3 or Key.NumPad3: CardMastered_Click(this, e); e.Handled = true; break;
            }
        }
    }

    // ---------- helpers ----------

    private string TagLabel(ReviewEntry entry) =>
        ReviewBook.TagLabel(entry.Type, entry.Tag, _entries.Where(e => e.Type == entry.Type && e.Tag == entry.Tag));

    private static Run MutedRun(string text)
    {
        var run = new Run(text);
        run.SetResourceReference(TextElement.ForegroundProperty, "Jolish.Muted");
        return run;
    }

    private static void AddNote(Panel panel, string? text, double fontSize)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            var note = Muted(text);
            note.FontSize = fontSize;
            note.Margin = new Thickness(0, 2, 0, 0);
            panel.Children.Add(note);
        }
    }

    private async Task RunAsync(Func<Task> update)
    {
        try
        {
            await update();
        }
        catch (Exception ex)
        {
            Log.Error("Review update failed", ex);
            ShowError(ex.Message);
        }
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
