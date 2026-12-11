using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Jolish.Core;
using Jolish.Services;

namespace Jolish.UI;

/// <summary>
/// Ask how to write something. Unlike the popup it stays open when focus moves away (you paste elsewhere and come
/// back to follow up); the same window is reused until closed.
/// </summary>
public partial class AskWindow : Window
{
    private CancellationTokenSource _cts = new();
    private ChatSession? _chat;
    private bool _busy;

    public AskWindow()
    {
        InitializeComponent();
        ShowPlaceholder();
        Loaded += (_, _) => FocusInput();
        Closed += async (_, _) =>
        {
            _cts.Cancel();
            await EndChatAsync();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
    }

    internal void FocusInput()
    {
        InputBox.Focus();
        Keyboard.Focus(InputBox);
    }

    private void InputBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            e.Handled = true;
            _ = SendAsync();
        }
    }

    private void Ask_Click(object sender, RoutedEventArgs e) => _ = SendAsync();

    private async void NewChat_Click(object sender, RoutedEventArgs e)
    {
        _cts.Cancel();
        _cts = new CancellationTokenSource();
        await EndChatAsync();
        Conversation.Children.Clear();
        ShowPlaceholder();
        FocusInput();
    }

    private async Task SendAsync()
    {
        var question = InputBox.Text.Trim();
        if (question.Length == 0 || _busy)
        {
            return;
        }

        if (question.Length > App.MaxChars)
        {
            question = question[..App.MaxChars];
        }

        _busy = true;
        AskButton.IsEnabled = false;
        InputBox.Clear();
        if (Conversation.Children.Count == 1 && Conversation.Children[0] is TextBlock { Tag: "placeholder" })
        {
            Conversation.Children.Clear();
        }

        Conversation.Children.Add(QuestionBubble(question));
        var answer = new TextBox { Text = "Thinking…", Style = (Style)FindResource("ResultText") };
        answer.SetResourceReference(ForegroundProperty, "Jolish.Muted");
        var copy = CopyButton(() => answer.Text);
        copy.IsEnabled = false;
        var header = new DockPanel { Margin = new Thickness(0, 10, 0, 2) };
        DockPanel.SetDock(copy, Dock.Right);
        header.Children.Add(copy);
        header.Children.Add(new TextBlock { Text = "🐈 Jolish", Style = (Style)FindResource("SectionTitle") });
        Conversation.Children.Add(header);
        Conversation.Children.Add(answer);
        Scroller.ScrollToEnd();

        var ct = _cts.Token;
        try
        {
            var settings = App.Current.Settings;
            _chat ??= await App.Current.Copilot.StartChatAsync(settings.Model, settings.EffectiveAsk, ct);
            var started = false;
            var result = await _chat.SendAsync(question, delta => Dispatcher.BeginInvoke(() =>
            {
                if (ct.IsCancellationRequested)
                {
                    return;
                }

                if (!started)
                {
                    answer.Text = "";
                    answer.SetResourceReference(ForegroundProperty, "Jolish.Text");
                    started = true;
                }

                answer.AppendText(delta);
                Scroller.ScrollToEnd();
            }), ct);
            await Dispatcher.InvokeAsync(() => { });  // flush queued deltas before replacing with the final text
            answer.Text = result;
            answer.SetResourceReference(ForegroundProperty, "Jolish.Text");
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
            answer.SetResourceReference(ForegroundProperty, "Jolish.Error");
            // The session may be unusable (e.g. after a reconnect); start fresh next time.
            await EndChatAsync();
        }
        finally
        {
            _busy = false;
            AskButton.IsEnabled = true;
            if (IsLoaded)
            {
                Scroller.ScrollToEnd();
                FocusInput();
            }
        }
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
        var hint = new TextBlock
        {
            Tag = "placeholder",
            Text = "Ask how to write something in English, e.g. \"How do I politely remind a teammate to review my PR?\" You can follow up to refine the answer.",
            TextWrapping = TextWrapping.Wrap,
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "Jolish.Muted");
        Conversation.Children.Add(hint);
    }

    private static Border QuestionBubble(string text)
    {
        var block = new TextBox { Text = text, Style = (Style)Application.Current.FindResource("ResultText") };
        var bubble = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(10, 6, 10, 6),
            Margin = new Thickness(60, 12, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = block,
        };
        bubble.SetResourceReference(Border.BackgroundProperty, "Jolish.BadgeBackground");
        return bubble;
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
}
