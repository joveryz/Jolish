using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Jolish.Core;
using Jolish.Services;
using static Jolish.Desktop.UI.Ui;

namespace Jolish.Desktop.UI;

/// <summary>The hotkey popup: translation (Chinese ⇄ English) plus, for English, automatic polish and review.</summary>
public partial class PopupWindow : Window
{
    private readonly string _text;
    private readonly TextLanguage _language;
    private readonly CancellationTokenSource _cts = new();
    private readonly UsageMeter _usage = new();
    private PixelRect _workArea;

    // For the XAML loader / previewer.
    public PopupWindow() : this("")
    {
    }

    internal PopupWindow(string selectedText)
    {
        InitializeComponent();

        _text = selectedText.Length > AppLimits.MaxChars ? selectedText[..AppLimits.MaxChars] : selectedText;
        _language = LanguageDetector.Detect(_text);
        _usage.Changed += () => Dispatcher.UIThread.Post(ShowUsage);
        SourceText.Text = _text;
        if (selectedText.Length > AppLimits.MaxChars)
        {
            TruncatedNote.Text = $"The selection is long; only the first {AppLimits.MaxChars} characters were used.";
            TruncatedNote.IsVisible = true;
        }

        TitleText.Text = _language == TextLanguage.Chinese ? "Jolish · Chinese to English" : "Jolish · English to Chinese";
        Header.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            {
                BeginMoveDrag(e);
            }
        };

        Opened += async (_, _) =>
        {
            if (_text.Length == 0)
            {
                return;
            }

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
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }

    internal bool IsPinned => PinButton.IsChecked == true;

    private static AppSettings Settings => App.Current.Settings;

    internal void ShowNear(PixelPoint cursor)
    {
        var screen = Screens.ScreenFromPoint(cursor) ?? Screens.Primary;
        _workArea = screen?.WorkingArea ?? default;
        var scaling = screen?.Scaling ?? 1;
        Position = new PixelPoint(cursor.X + (int)(4 * scaling), cursor.Y + (int)(12 * scaling));
        Show();
        KeepInsideWorkArea();
        Activate();
    }

    private void KeepInsideWorkArea()
    {
        if (_workArea.Width == 0)
        {
            return;
        }

        var size = PixelSize.FromSize(FrameSize ?? ClientSize, DesktopScaling);
        Position = new PixelPoint(
            Math.Max(_workArea.X, Math.Min(Position.X, _workArea.Right - size.Width)),
            Math.Max(_workArea.Y, Math.Min(Position.Y, _workArea.Bottom - size.Height)));
    }

    private void ShowUsage()
    {
        UsageText.Text = UsageMeter.Format(_usage.Credits, _usage.Incomplete);
        UsageText.IsVisible = true;
    }

    private void Close_Click(object? sender, RoutedEventArgs e) => Close();

    // ---------- English → Chinese + polish ----------

    private async Task RunEnToZhAsync()
    {
        var translationPanel = new StackPanel();
        var polishPanel = new StackPanel();
        ResultPanel.Children.Add(translationPanel);
        ResultPanel.Children.Add(polishPanel);
        // Separate sessions run side by side; each section fills in (or retries) on its own.
        await Task.WhenAll(RunTranslationAsync(translationPanel), RunPolishAsync(polishPanel));
    }

    private async Task RunTranslationAsync(StackPanel host)
    {
        host.Children.Clear();
        var output = ResultText("Translating…", muted: true);
        var copy = CopyButton(() => output.Text ?? "");
        copy.IsEnabled = false;
        var section = Section("🌐 Chinese", output, copy);
        host.Children.Add(section);

        await RunWithErrorAsync(section, async () =>
        {
            var started = false;
            var result = await App.Current.Copilot.TranslateToChineseAsync(_text, Settings.Model, Settings.EffectiveEnToZh,
                delta => Dispatcher.UIThread.Post(() =>
                {
                    if (!started)
                    {
                        output.Text = "";
                        output.Res(TextBlock.ForegroundProperty, "Jolish.Text");
                        started = true;
                    }

                    output.Text += delta;
                }), _usage, _cts.Token);
            await Dispatcher.UIThread.InvokeAsync(() => { });  // flush queued deltas before replacing with the final text
            output.Text = result;
            output.Res(TextBlock.ForegroundProperty, "Jolish.Text");
            copy.IsEnabled = true;
        }, retry: () => _ = RunTranslationAsync(host));
    }

    private async Task RunPolishAsync(StackPanel host)
    {
        host.Children.Clear();
        var section = Section("✍️ Polished", Muted("Polishing…"));
        host.Children.Add(section);

        await RunWithErrorAsync(section, async () =>
        {
            var system = Prompts.BuildPolishSystem(Settings.EffectivePolish, App.Current.Review.GetPolishContext());
            var result = await App.Current.Copilot.PolishAsync(_text, Settings.Model, system, _usage, _cts.Token);

            host.Children.Clear();
            var diff = WordDiff.Compute(_text, result.Polished);
            host.Children.Add(Section($"✍️ Polished ({WordDiff.CountChanges(diff)})", DiffBlock(diff), CopyButton(() => result.Polished)));

            var issues = result.Issues;
            var issuesPanel = new StackPanel();
            if (issues.Count == 0)
            {
                issuesPanel.Children.Add(new TextBlock { Text = "No notable issues.", TextWrapping = TextWrapping.Wrap }.Res(TextBlock.ForegroundProperty, "Jolish.Text"));
            }

            var choices = issues.Select(issue => (Issue: issue, Box: new CheckBox { IsChecked = true })).ToList();
            foreach (var (issue, box) in choices)
            {
                ToolTip.SetTip(box, "Save this one to the review book");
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
    private static Control SavePanel(IReadOnlyList<(PolishIssue Issue, CheckBox Box)> choices)
    {
        var save = new Button { Content = "Save", Classes = { "secondary" }, VerticalAlignment = VerticalAlignment.Center };
        var openReview = new Button { Content = "Open review book", Classes = { "flat" }, FontSize = 12, IsVisible = false, VerticalAlignment = VerticalAlignment.Center }
            .Res(Button.ForegroundProperty, "Jolish.Accent");
        openReview.Click += (_, _) => App.Current.OpenReview();
        var status = new TextBlock { FontSize = 12, Margin = new Thickness(10, 0, 0, 0), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Inlines = [] }
            .Res(TextBlock.ForegroundProperty, "Jolish.Muted");

        void Refresh()
        {
            var selected = choices.Count(c => c.Box.IsChecked == true);
            save.IsEnabled = selected > 0;
            status.Text = $"{selected} of {choices.Count} selected";
        }

        foreach (var (_, box) in choices)
        {
            box.IsCheckedChanged += (_, _) => Refresh();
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
                save.IsVisible = false;
                status.Margin = new Thickness(0);
                openReview.IsVisible = true;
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
        return new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0), Children = { save, status, openReview } };
    }

    private static async Task<bool> SaveToReviewAsync(IReadOnlyList<PolishIssue> issues, TextBlock status)
    {
        try
        {
            var r = await App.Current.Review.AddAsync(issues, DateTimeOffset.Now);
            var parts = new List<string> { $"{r.Added} new" };
            if (r.Repeated > 0) parts.Add($"{r.Repeated} seen before (count +1)");
            if (r.AlreadySaved > 0) parts.Add($"{r.AlreadySaved} already saved");
            status.Text = $"✓ Saved to review book: {string.Join(", ", parts)}";
            status.Res(TextBlock.ForegroundProperty, "Jolish.Muted");
            return true;
        }
        catch (Exception ex)
        {
            Log.Error("Save to review failed", ex);
            status.Text = $"Could not save to the review book: {ex.Message}";
            status.Res(TextBlock.ForegroundProperty, "Jolish.Error");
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
            var result = await App.Current.Copilot.TranslateToEnglishAsync(_text, Settings.Model, Settings.EffectiveZhToEn, _usage, _cts.Token);
            list.Children.Clear();
            foreach (var v in result.Versions)
            {
                var header = new DockPanel { Margin = new Thickness(0, 10, 0, 2) };
                var copy = CopyButton(() => v.Text);
                DockPanel.SetDock(copy, Dock.Right);
                header.Children.Add(copy);
                header.Children.Add(Badge(v.Style));
                list.Children.Add(header);
                list.Children.Add(ResultText(v.Text, muted: false));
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

            var retryButton = new Button { Content = "Retry", Classes = { "flat" }, HorizontalAlignment = HorizontalAlignment.Left };
            retryButton.Click += (_, _) => retry();
            section.Children.Add(new TextBlock { Text = CopilotService.Describe(ex), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) }
                .Res(TextBlock.ForegroundProperty, "Jolish.Error"));
            section.Children.Add(retryButton);
        }
    }

    private static SelectableTextBlock ResultText(string text, bool muted) =>
        new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap }.Res(TextBlock.ForegroundProperty, muted ? "Jolish.Muted" : "Jolish.Text");

    private static SelectableTextBlock DiffBlock(IEnumerable<DiffPart> diff)
    {
        var block = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 22, Inlines = [] }.Res(TextBlock.ForegroundProperty, "Jolish.Text");
        foreach (var part in diff)
        {
            switch (part.Op)
            {
                case DiffOp.Delete:
                    var deleted = ColoredRun(part.Text, "Jolish.DeleteText", "Jolish.DeleteBackground");
                    deleted.TextDecorations = TextDecorations.Strikethrough;
                    block.Inlines!.Add(deleted);
                    break;
                case DiffOp.Insert:
                    block.Inlines!.Add(ColoredRun(part.Text, "Jolish.InsertText", "Jolish.InsertBackground"));
                    break;
                default:
                    block.Inlines!.Add(new Run(part.Text));
                    break;
            }
        }

        return block;
    }

    private static Border IssueCard(PolishIssue issue, CheckBox select)
    {
        var type = IssueTypes.Normalize(issue.Type);
        var panel = new StackPanel();
        panel.Children.Add(Badge($"{IssueTypes.Label(type)} · {issue.Tag}"));

        var change = new SelectableTextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0), Inlines = [] }.Res(TextBlock.ForegroundProperty, "Jolish.Text");
        if (type == IssueTypes.Sentence)
        {
            change.Inlines!.Add(new Run(issue.Corrected) { FontWeight = FontWeight.SemiBold });
        }
        else
        {
            change.Inlines!.Add(ColoredRun("❌ " + issue.Original, "Jolish.DeleteText"));
            change.Inlines.Add(new Run("  →  "));
            change.Inlines.Add(ColoredRun("✅ " + issue.Corrected, "Jolish.InsertText"));
        }

        panel.Children.Add(change);
        var note = type == IssueTypes.Sentence ? issue.Translation : issue.Explanation;
        if (!string.IsNullOrWhiteSpace(note))
        {
            var noteBlock = Muted(note, 13);
            noteBlock.Margin = new Thickness(0, 2, 0, 0);
            panel.Children.Add(noteBlock);
        }

        select.VerticalAlignment = VerticalAlignment.Top;
        select.Margin = new Thickness(0, -4, 4, 0);
        select.MinWidth = 0;
        var row = new DockPanel();
        DockPanel.SetDock(select, Dock.Left);
        row.Children.Add(select);
        row.Children.Add(panel);

        return new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(0, 8), Child = row }
            .Res(Border.BorderBrushProperty, "Jolish.Hairline");
    }
}
