using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Jolish.Core;
using Jolish.Services;

namespace Jolish.UI;

public partial class PopupWindow : Window
{
    private readonly string _text;
    private readonly TextLanguage _language;
    private readonly CancellationTokenSource _cts = new();
    private Rect _workArea;

    internal PopupWindow(string selectedText)
    {
        InitializeComponent();

        _text = selectedText.Length > App.MaxChars ? selectedText[..App.MaxChars] : selectedText;
        _language = LanguageDetector.Detect(_text);
        SourceText.Text = _text;
        if (selectedText.Length > App.MaxChars)
        {
            TruncatedNote.Text = $"The selection is long; only the first {App.MaxChars} characters were used.";
            TruncatedNote.Visibility = Visibility.Visible;
        }

        TitleText.Text = _language == TextLanguage.Chinese ? "Jolish · Chinese to English" : "Jolish · English to Chinese";

        Loaded += async (_, _) =>
        {
            if (_language == TextLanguage.Chinese)
            {
                await RunZhToEnAsync();
            }
            else
            {
                await RunEnToZhAsync();
            }
        };
        Deactivated += (_, _) =>
        {
            if (!IsPinned && IsVisible)
            {
                Close();
            }
        };
        Closed += (_, _) => _cts.Cancel();
        SizeChanged += (_, _) => KeepInsideWorkArea();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }

    internal bool IsPinned => PinButton.IsChecked == true;

    private static AppSettings Settings => App.Current.Settings;

    internal void ShowNearCursor()
    {
        NativeMethods.GetCursorPos(out var cursor);
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(cursor.X, cursor.Y));

        // Place roughly before Show (to avoid a flash at 0,0), then correct with the real DPI.
        Left = cursor.X;
        Top = cursor.Y;
        Show();

        var dpi = VisualTreeHelper.GetDpi(this);
        var wa = screen.WorkingArea;
        _workArea = new Rect(wa.Left / dpi.DpiScaleX, wa.Top / dpi.DpiScaleY, wa.Width / dpi.DpiScaleX, wa.Height / dpi.DpiScaleY);
        Left = cursor.X / dpi.DpiScaleX + 4;
        Top = cursor.Y / dpi.DpiScaleY + 12;
        KeepInsideWorkArea();
        Activate();
    }

    private void KeepInsideWorkArea()
    {
        if (_workArea.IsEmpty)
        {
            return;
        }

        Left = Math.Max(_workArea.Left, Math.Min(Left, _workArea.Right - ActualWidth));
        Top = Math.Max(_workArea.Top, Math.Min(Top, _workArea.Bottom - ActualHeight));
    }

    // ---------- English → Chinese (+ optional polish) ----------

    private async Task RunEnToZhAsync()
    {
        var output = ResultTextBox("Translating…", muted: true);
        var copy = CopyButton(() => output.Text);
        copy.IsEnabled = false;
        var section = Section("🌐 Chinese", output, copy);
        ResultPanel.Children.Add(section);

        var polishButton = new Button
        {
            Content = "Polish & Review",
            Style = (Style)FindResource("SecondaryButton"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 14, 0, 0),
            ToolTip = "Polish English you wrote and point out issues; you choose which ones to save to the review book",
        };
        var polishPanel = new StackPanel();
        polishButton.Click += async (_, _) =>
        {
            polishButton.Visibility = Visibility.Collapsed;
            await RunPolishAsync(polishPanel);
        };
        ResultPanel.Children.Add(polishButton);
        ResultPanel.Children.Add(polishPanel);

        await RunWithErrorAsync(section, async () =>
        {
            var started = false;
            var result = await App.Current.Copilot.TranslateToChineseAsync(_text, Settings.Model, Settings.EffectiveEnToZh,
                delta => Dispatcher.BeginInvoke(() =>
                {
                    if (!started)
                    {
                        output.Text = "";
                        output.SetResourceReference(ForegroundProperty, "Jolish.Text");
                        started = true;
                    }

                    output.AppendText(delta);
                }), _cts.Token);
            await Dispatcher.InvokeAsync(() => { });  // flush queued deltas before replacing with the final text
            output.Text = result;
            output.SetResourceReference(ForegroundProperty, "Jolish.Text");
            copy.IsEnabled = true;
        }, retry: () => { ResultPanel.Children.Clear(); _ = RunEnToZhAsync(); });
    }

    private async Task RunPolishAsync(StackPanel host)
    {
        host.Children.Clear();
        var section = Section("✍️ Polished", Muted("Polishing…"));
        host.Children.Add(section);

        await RunWithErrorAsync(section, async () =>
        {
            var system = Prompts.BuildPolishSystem(Settings.EffectivePolish, App.Current.Review.GetPolishContext());
            var result = await App.Current.Copilot.PolishAsync(_text, Settings.Model, system, _cts.Token);

            host.Children.Clear();
            var diff = WordDiff.Compute(_text, result.Polished);
            host.Children.Add(Section($"✍️ Polished ({WordDiff.CountChanges(diff)})", DiffBlock(diff), CopyButton(() => result.Polished)));

            var issues = result.Issues.Where(i => !string.IsNullOrWhiteSpace(i.Corrected)).ToList();
            var issuesPanel = new StackPanel();
            if (issues.Count == 0)
            {
                var noIssues = Muted("No notable issues.");
                noIssues.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Text");
                issuesPanel.Children.Add(noIssues);
            }

            var choices = issues.Select(issue => (Issue: issue, Box: new CheckBox { IsChecked = true, ToolTip = "Save this one to the review book" })).ToList();
            foreach (var (issue, box) in choices)
            {
                issuesPanel.Children.Add(IssueCard(issue, box));
            }

            host.Children.Add(Section($"📝 Issues ({issues.Count})", issuesPanel));

            if (choices.Count > 0)
            {
                host.Children.Add(SavePanel(choices));
            }
        }, retry: () => _ = RunPolishAsync(host));
    }

    /// <summary>Nothing is saved until the user clicks Save; all issues are pre-selected.</summary>
    private UIElement SavePanel(IReadOnlyList<(PolishIssue Issue, CheckBox Box)> choices)
    {
        var save = new Button { Content = "Save", Style = (Style)FindResource("SecondaryButton"), VerticalAlignment = VerticalAlignment.Center };
        var status = new TextBlock { FontSize = 12, Margin = new Thickness(10, 0, 0, 0), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        status.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Muted");

        void Refresh()
        {
            var selected = choices.Count(c => c.Box.IsChecked == true);
            save.IsEnabled = selected > 0;
            status.Text = $"{selected} of {choices.Count} selected";
        }

        foreach (var (_, box) in choices)
        {
            box.Checked += (_, _) => Refresh();
            box.Unchecked += (_, _) => Refresh();
        }

        save.Click += async (_, _) =>
        {
            var selected = choices.Where(c => c.Box.IsChecked == true).Select(c => c.Issue).ToList();
            save.IsEnabled = false;
            foreach (var (_, box) in choices)
            {
                box.IsEnabled = false;
            }

            if (await SaveToReviewAsync(selected, status))
            {
                save.Visibility = Visibility.Collapsed;
                status.Margin = new Thickness(0);
            }
            else
            {
                foreach (var (_, box) in choices)
                {
                    box.IsEnabled = true;
                }

                save.IsEnabled = true;
            }
        };

        Refresh();
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
        panel.Children.Add(save);
        panel.Children.Add(status);
        return panel;
    }

    private static async Task<bool> SaveToReviewAsync(IReadOnlyList<PolishIssue> issues, TextBlock status)
    {
        status.Inlines.Clear();
        try
        {
            var r = await App.Current.Review.AddAsync(issues, DateTimeOffset.Now);
            status.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Muted");
            var parts = new List<string> { $"{r.Added} new" };
            if (r.Repeated > 0) parts.Add($"{r.Repeated} seen before (count +1)");
            if (r.AlreadySaved > 0) parts.Add($"{r.AlreadySaved} already saved");
            status.Inlines.Add($"✓ Saved to review book: {string.Join(", ", parts)}  ");
            var link = new Hyperlink(new Run("Open review book"));
            link.SetResourceReference(TextElement.ForegroundProperty, "Jolish.Accent");
            link.Click += (_, _) => App.Current.OpenReviewBook();
            status.Inlines.Add(link);
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Save to review failed", ex);
            status.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Error");
            status.Text = $"Could not save to the review book: {ex.Message}";
            return false;
        }
    }

    // ---------- Chinese → English ----------

    private async Task RunZhToEnAsync()
    {
        var list = new StackPanel();
        list.Children.Add(Muted("Translating… (3 versions)"));
        var section = Section("🌐 English", list);
        ResultPanel.Children.Add(section);

        await RunWithErrorAsync(section, async () =>
        {
            var result = await App.Current.Copilot.TranslateToEnglishAsync(_text, Settings.Model, Settings.EffectiveZhToEn, _cts.Token);
            list.Children.Clear();
            foreach (var v in result.Versions)
            {
                var header = new DockPanel { Margin = new Thickness(0, 10, 0, 2) };
                var copy = CopyButton(() => v.Text);
                DockPanel.SetDock(copy, Dock.Right);
                header.Children.Add(copy);
                header.Children.Add(Badge(v.Style));
                list.Children.Add(header);
                list.Children.Add(ResultTextBox(v.Text, muted: false));
            }
        }, retry: () => { ResultPanel.Children.Clear(); _ = RunZhToEnAsync(); });
    }

    // ---------- helpers ----------

    private async Task RunWithErrorAsync(StackPanel section, Func<Task> work, Action retry)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException) when (_cts.IsCancellationRequested)
        {
            // Window closed.
        }
        catch (Exception ex)
        {
            Log.Error("Copilot request failed", ex);
            if (_cts.IsCancellationRequested)
            {
                return;
            }

            var error = new TextBlock
            {
                Text = CopilotService.Describe(ex),
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0),
            };
            error.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Error");
            var retryButton = new Button { Content = "Retry", Style = (Style)FindResource("FlatButton"), HorizontalAlignment = HorizontalAlignment.Left };
            retryButton.Click += (_, _) => retry();
            section.Children.Add(error);
            section.Children.Add(retryButton);
        }
    }

    private StackPanel Section(string title, UIElement content, Button? copy = null)
    {
        var header = new DockPanel { Margin = new Thickness(0, 12, 0, 4) };
        if (copy is not null)
        {
            DockPanel.SetDock(copy, Dock.Right);
            header.Children.Add(copy);
        }

        header.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("SectionTitle") });
        var panel = new StackPanel();
        panel.Children.Add(header);
        panel.Children.Add(content);
        return panel;
    }

    private TextBox ResultTextBox(string text, bool muted)
    {
        var box = new TextBox { Text = text, Style = (Style)FindResource("ResultText") };
        box.SetResourceReference(ForegroundProperty, muted ? "Jolish.Muted" : "Jolish.Text");
        return box;
    }

    private static TextBlock Muted(string text)
    {
        var block = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Muted");
        return block;
    }

    private Button CopyButton(Func<string> getText)
    {
        var button = new Button { Content = "📋", ToolTip = "Copy", Style = (Style)FindResource("FlatButton") };
        button.Click += async (_, _) =>
        {
            await SelectionReader.RetryClipboardAsync(() => Clipboard.SetText(getText()));
            button.Content = "✓";
            await Task.Delay(1000);
            button.Content = "📋";
        };
        return button;
    }

    private static Border Badge(string text)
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

    private static TextBlock DiffBlock(IEnumerable<DiffPart> diff)
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Text");
        foreach (var part in diff)
        {
            var run = new Run(part.Text);
            switch (part.Op)
            {
                case DiffOp.Delete:
                    run.SetResourceReference(TextElement.ForegroundProperty, "Jolish.DeleteText");
                    run.SetResourceReference(TextElement.BackgroundProperty, "Jolish.DeleteBackground");
                    run.TextDecorations = TextDecorations.Strikethrough;
                    break;
                case DiffOp.Insert:
                    run.SetResourceReference(TextElement.ForegroundProperty, "Jolish.InsertText");
                    run.SetResourceReference(TextElement.BackgroundProperty, "Jolish.InsertBackground");
                    break;
            }

            block.Inlines.Add(run);
        }

        return block;
    }

    private static Border IssueCard(PolishIssue issue, CheckBox select)
    {
        var type = IssueTypes.Normalize(issue.Type);
        var panel = new StackPanel();
        panel.Children.Add(Badge($"{IssueTypes.Label(type)} · {issue.Tag}"));

        var change = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) };
        change.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Text");
        if (type == IssueTypes.Sentence)
        {
            change.Inlines.Add(new Run(issue.Corrected) { FontWeight = FontWeights.SemiBold });
        }
        else
        {
            var wrong = new Run("❌ " + issue.Original);
            wrong.SetResourceReference(TextElement.ForegroundProperty, "Jolish.DeleteText");
            var right = new Run("✅ " + issue.Corrected);
            right.SetResourceReference(TextElement.ForegroundProperty, "Jolish.InsertText");
            change.Inlines.Add(wrong);
            change.Inlines.Add(new Run("  →  "));
            change.Inlines.Add(right);
        }

        panel.Children.Add(change);

        var note = type == IssueTypes.Sentence ? issue.Translation : issue.Explanation;
        if (!string.IsNullOrWhiteSpace(note))
        {
            var noteBlock = Muted(note);
            noteBlock.FontSize = 13;
            noteBlock.Margin = new Thickness(0, 2, 0, 0);
            panel.Children.Add(noteBlock);
        }

        select.VerticalAlignment = VerticalAlignment.Top;
        select.Margin = new Thickness(0, 1, 8, 0);
        select.MinWidth = 0;
        var row = new DockPanel();
        DockPanel.SetDock(select, Dock.Left);
        row.Children.Add(select);
        row.Children.Add(panel);

        var card = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 8, 0, 8), Child = row };
        card.SetResourceReference(Border.BorderBrushProperty, "Jolish.Hairline");
        return card;
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
