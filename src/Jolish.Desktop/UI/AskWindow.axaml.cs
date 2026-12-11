using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Jolish.Core;
using Jolish.Services;
using static Jolish.Desktop.UI.Ui;

namespace Jolish.Desktop.UI;

/// <summary>
/// Ask how to write something. Stays open when focus moves away (copy, paste elsewhere, come back to follow up);
/// the same window is reused until closed.
/// </summary>
public partial class AskWindow : Window
{
    private CancellationTokenSource _cts = new();
    private ChatSession? _chat;
    private bool _busy;
    private UsageMeter _usage = null!;
    private TextBlock? _answerUsage;
    private double _answerBaseline;

    public AskWindow()
    {
        InitializeComponent();
        HintText.Text = $"Enter to send · Shift+Enter for a new line · Esc to close";
        ResetUsage();
        ShowPlaceholder();
        // Tunnel so Enter is seen before the multi-line TextBox inserts a newline.
        InputBox.AddHandler(KeyDownEvent, InputBox_KeyDown, RoutingStrategies.Tunnel);
        Opened += (_, _) => FocusInput();
        Closed += async (_, _) =>
        {
            _cts.Cancel();
            await EndChatAsync();
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }

    internal void FocusInput() => Dispatcher.UIThread.Post(() => InputBox.Focus());

    private void InputBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            _ = SendAsync();
        }
    }

    private void Ask_Click(object? sender, RoutedEventArgs e) => _ = SendAsync();

    private async void NewChat_Click(object? sender, RoutedEventArgs e)
    {
        _cts.Cancel();
        _cts = new CancellationTokenSource();
        await EndChatAsync();
        Conversation.Children.Clear();
        ResetUsage();
        ShowPlaceholder();
        FocusInput();
    }

    private async Task SendAsync()
    {
        var question = InputBox.Text?.Trim() ?? "";
        if (question.Length == 0 || _busy)
        {
            return;
        }

        if (question.Length > AppLimits.MaxChars)
        {
            question = question[..AppLimits.MaxChars];
        }

        _busy = true;
        AskButton.IsEnabled = false;
        InputBox.Text = "";
        if (Conversation.Children is [TextBlock { Tag: "placeholder" }])
        {
            Conversation.Children.Clear();
        }

        Conversation.Children.Add(QuestionBubble(question));
        var answer = new SelectableTextBlock { Text = "Thinking…", TextWrapping = TextWrapping.Wrap }.Res(TextBlock.ForegroundProperty, "Jolish.Muted");
        var copy = CopyButton(() => answer.Text ?? "");
        copy.IsEnabled = false;
        var answerUsage = new TextBlock { Classes = { "hint" }, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(answerUsage, "AI credits used by this answer");
        var header = new DockPanel { Margin = new Thickness(0, 10, 0, 2) };
        DockPanel.SetDock(copy, Dock.Right);
        DockPanel.SetDock(answerUsage, Dock.Right);
        header.Children.Add(copy);
        header.Children.Add(answerUsage);
        header.Children.Add(new TextBlock { Text = "🐈 Jolish", Classes = { "section" } });
        _answerUsage = answerUsage;
        _answerBaseline = _usage.Credits;
        Conversation.Children.Add(header);
        Conversation.Children.Add(answer);
        Scroller.ScrollToEnd();

        var ct = _cts.Token;
        try
        {
            var settings = App.Current.Settings;
            _chat ??= await App.Current.Copilot.StartChatAsync(settings.Model, settings.EffectiveAsk, _usage, ct);
            var started = false;
            var result = await _chat.SendAsync(question, delta => Dispatcher.UIThread.Post(() =>
            {
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                if (!started)
                {
                    answer.Text = "";
                    answer.Res(TextBlock.ForegroundProperty, "Jolish.Text");
                    started = true;
                }

                answer.Text += delta;
                Scroller.ScrollToEnd();
            }), ct);
            await Dispatcher.UIThread.InvokeAsync(() => { });  // flush queued deltas before replacing with the final text
            answer.Text = result;
            answer.Res(TextBlock.ForegroundProperty, "Jolish.Text");
            copy.IsEnabled = true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // New chat or window closed.
        }
        catch (Exception ex)
        {
            Log.Error("Ask request failed", ex);
            answer.Text = CopilotService.Describe(ex);
            answer.Res(TextBlock.ForegroundProperty, "Jolish.Error");
            // The session may be unusable (e.g. after a reconnect); start fresh next time.
            await EndChatAsync();
        }
        finally
        {
            _busy = false;
            AskButton.IsEnabled = true;
            if (IsVisible)
            {
                Scroller.ScrollToEnd();
                FocusInput();
            }
        }
    }

    /// <summary>A fresh meter per chat; late reports from an ended chat's meter are ignored.</summary>
    private void ResetUsage()
    {
        var meter = new UsageMeter();
        meter.Changed += () => Dispatcher.UIThread.Post(() =>
        {
            if (ReferenceEquals(meter, _usage))
            {
                UsageText.Text = "Total " + UsageMeter.Format(meter.Credits, meter.Incomplete);
                UsageText.IsVisible = true;
                // Requests are one at a time, so everything since the answer started belongs to it.
                if (_answerUsage is not null)
                {
                    _answerUsage.Text = UsageMeter.Format(meter.Credits - _answerBaseline, meter.Incomplete);
                }
            }
        });
        _usage = meter;
        _answerUsage = null;
        _answerBaseline = 0;
        UsageText.IsVisible = false;
    }

    private async Task EndChatAsync()
    {
        var chat = _chat;
        _chat = null;
        if (chat is not null)
        {
            try
            {
                await chat.DisposeAsync();
            }
            catch (Exception ex)
            {
                Log.Info($"Ending chat failed: {ex.GetType().Name}");
            }
        }
    }

    private void ShowPlaceholder()
    {
        var hint = Muted("Ask how to write something in English, e.g. \"How do I politely remind a teammate to review my PR?\" You can follow up to refine the answer.");
        hint.Tag = "placeholder";
        Conversation.Children.Add(hint);
    }

    private static Border QuestionBubble(string text) =>
        new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6),
            Margin = new Thickness(60, 12, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = new SelectableTextBlock { Text = text, TextWrapping = TextWrapping.Wrap }.Res(TextBlock.ForegroundProperty, "Jolish.Text"),
        }.Res(Border.BackgroundProperty, "Jolish.BadgeBackground");
}
