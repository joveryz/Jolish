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

        TitleText.Text = _language == TextLanguage.Chinese ? "Jolish  ·  Chinese → English" : "Jolish  ·  English → Chinese";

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
        var section = Section("Chinese", output, copy);
        ResultPanel.Children.Add(section);

        var polishButton = new Button
        {
            Content = "✍️ Polish & review (saves to review book)",
            Style = (Style)FindResource("PrimaryButton"),
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 14, 0, 0),
            ToolTip = "Use only on English you wrote: polishes it, points out issues, and saves them to the review book",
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
        var section = Section("✍️ Polished", Muted("Polishing… (a few seconds)"));
        host.Children.Add(section);

        await RunWithErrorAsync(section, async () =>
        {
            var system = Prompts.BuildPolishSystem(Settings.EffectivePolish, App.Current.Review.GetPolishContext());
            var result = await App.Current.Copilot.PolishAsync(_text, Settings.Model, system, _cts.Token);

            host.Children.Clear();
            host.Children.Add(Section("✍️ Polished (changes highlighted)", DiffBlock(_text, result.Polished), CopyButton(() => result.Polished)));

            var issues = result.Issues.Where(i => !string.IsNullOrWhiteSpace(i.Corrected)).ToList();
            var issuesPanel = new StackPanel();
            if (issues.Count == 0)
            {
                issuesPanel.Children.Add(Muted("No notable issues 👍"));
            }

            foreach (var issue in issues)
            {
                issuesPanel.Children.Add(IssueCard(issue));
            }

            host.Children.Add(Section($"📝 Issues ({issues.Count})", issuesPanel));

            if (issues.Count > 0)
            {
                host.Children.Add(await SaveToReviewAsync(issues));
            }
        }, retry: () => _ = RunPolishAsync(host));
    }

    private static async Task<UIElement> SaveToReviewAsync(IReadOnlyList<PolishIssue> issues)
    {
        var text = new TextBlock { FontSize = 12, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
        try
        {
            var r = await App.Current.Review.AddAsync(issues, DateTimeOffset.Now);
            text.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Muted");
            var parts = new List<string> { $"{r.Added} new" };
            if (r.Repeated > 0) parts.Add($"{r.Repeated} seen before (count +1)");
            if (r.AlreadySaved > 0) parts.Add($"{r.AlreadySaved} already saved");
            text.Inlines.Add($"✓ Saved to review book: {string.Join(", ", parts)}  ");
            var link = new Hyperlink(new Run("Open review book"));
            link.SetResourceReference(TextElement.ForegroundProperty, "Jolish.Accent");
            link.Click += (_, _) => App.Current.OpenReviewBook();
            text.Inlines.Add(link);
        }
        catch (Exception ex)
        {
            Log.Error("Save to review failed", ex);
            text.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Error");
            text.Text = $"Could not save to the review book: {ex.Message}";
        }

        return text;
    }

    // ---------- Chinese → English ----------

    private async Task RunZhToEnAsync()
    {
        var list = new StackPanel();
        list.Children.Add(Muted("Translating… (3 versions)"));
        var section = Section("English", list);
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

    private static TextBlock DiffBlock(string original, string polished)
    {
        var block = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 22 };
        block.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Text");
        foreach (var part in WordDiff.Compute(original, polished))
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

    private static Border IssueCard(PolishIssue issue)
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

        var card = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 8, 0, 8), Child = panel };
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
