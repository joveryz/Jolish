using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Jolish.Core;
using Jolish.Services;
using Jolish.UI;

namespace Jolish;

public partial class App : Application
{
    /// <summary>Guards against accidentally sending a huge selection (token cost).</summary>
    internal const int MaxChars = 4000;

    private Mutex? _singleInstance;
    private TrayIcon? _tray;
    private HotkeyService? _hotkey;
    private PopupWindow? _popup;
    private bool _readingSelection;
    private bool _paused;
    private DispatcherTimer? _dailyTimer;

    internal static new App Current => (App)Application.Current;

    internal AppSettings Settings { get; private set; } = new();
    internal CopilotService Copilot { get; } = new();
    internal ReviewStore Review { get; private set; } = new(AppPaths.DefaultReviewDir);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\Jolish.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("Jolish is already running (see the tray).", "Jolish");
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Log.Error("Unhandled UI exception", args.Exception);
            _tray?.ShowError(args.Exception.Message);
            args.Handled = true;
        };
        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            Log.Error("Unobserved task exception", args.Exception);
            args.SetObserved();
        };

        Settings = AppSettings.Load();
        ThemeManager.Apply(Settings.Theme);
        Review = new ReviewStore(Settings.ReviewDirectory);

        _tray = new TrayIcon(OpenAsk, OpenReviewBook, OpenSettings, () => _ = ConnectAsync(), SetPaused, () => Shutdown());
        _hotkey = new HotkeyService();
        _hotkey.Pressed += OnHotkeyPressed;
        // Register independently so one conflicting hotkey doesn't disable the other.
        foreach (var (action, hotkey) in new[] { (HotkeyAction.Translate, Settings.Hotkey), (HotkeyAction.Ask, Settings.AskHotkey) })
        {
            if (!RegisterHotkey(action, hotkey, out var error))
            {
                _tray.ShowError(error);
            }
        }

        // Regenerate the review book once a day so "Today's review" rotates even on days without new entries.
        _ = Review.RenderAsync(DateTimeOffset.Now);
        _dailyTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        var lastDay = DateTime.Today;
        _dailyTimer.Tick += (_, _) =>
        {
            if (DateTime.Today != lastDay)
            {
                lastDay = DateTime.Today;
                _ = Review.RenderAsync(DateTimeOffset.Now);
            }
        };
        _dailyTimer.Start();

        _ = ConnectAsync();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _dailyTimer?.Stop();
        ThemeManager.Shutdown();
        _hotkey?.Dispose();
        _tray?.Dispose();
        try
        {
            Copilot.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        }
        catch (Exception ex)
        {
            Log.Error("Copilot shutdown failed", ex);
        }

        _singleInstance?.Dispose();
        base.OnExit(e);
    }

    private async Task ConnectAsync()
    {
        _tray?.SetStatus("Connecting to Copilot…");
        try
        {
            await Copilot.ConnectAsync();
            _tray?.SetStatus(ReadyStatus);
        }
        catch (Exception ex)
        {
            Log.Error("Copilot connect failed", ex);
            _tray?.SetStatus("Not connected to Copilot");
            _tray?.ShowError(CopilotService.Describe(ex));
        }
    }

    private string ReadyStatus => $"Ready · {Settings.Hotkey} translate · {Settings.AskHotkey} ask";

    internal bool RegisterHotkey(HotkeyAction action, string hotkey, out string error)
    {
        error = "";
        if (!HotkeyGesture.TryParse(hotkey, out var gesture))
        {
            error = $"Invalid hotkey: {hotkey}";
            return false;
        }

        if (!_hotkey!.Register(action, gesture))
        {
            error = $"Could not register hotkey {gesture}; another app may be using it. Pick a different one in Settings.";
            return false;
        }

        return true;
    }

    /// <summary>Re-registers both hotkeys (so they can be swapped); on any failure the previous ones are restored.</summary>
    internal bool TryChangeHotkeys(string translate, string ask, out string error)
    {
        error = "";
        if (!HotkeyGesture.TryParse(translate, out var t) || !HotkeyGesture.TryParse(ask, out var a))
        {
            error = "Invalid hotkey.";
            return false;
        }

        if (t == a)
        {
            error = "The translate and ask hotkeys must be different.";
            return false;
        }

        _hotkey!.Unregister(HotkeyAction.Translate);
        _hotkey.Unregister(HotkeyAction.Ask);
        if (RegisterHotkey(HotkeyAction.Translate, translate, out error) && RegisterHotkey(HotkeyAction.Ask, ask, out error))
        {
            return true;
        }

        _hotkey.Unregister(HotkeyAction.Translate);
        _hotkey.Unregister(HotkeyAction.Ask);
        RegisterHotkey(HotkeyAction.Translate, Settings.Hotkey, out _);
        RegisterHotkey(HotkeyAction.Ask, Settings.AskHotkey, out _);
        return false;
    }

    internal void ApplySettings(AppSettings updated)
    {
        var directoryChanged = !string.Equals(updated.ReviewDirectory, Settings.ReviewDirectory, StringComparison.OrdinalIgnoreCase);
        Settings = updated;
        Settings.Save();
        StartupRegistration.Apply(Settings.StartWithWindows);
        ThemeManager.Apply(Settings.Theme);
        if (directoryChanged)
        {
            Review = new ReviewStore(Settings.ReviewDirectory);
            _ = Review.RenderAsync(DateTimeOffset.Now);
        }

        if (Copilot.IsConnected)
        {
            _tray?.SetStatus(ReadyStatus);
        }
    }

    private void SetPaused(bool paused)
    {
        _paused = paused;
        _tray?.SetStatus(paused ? "Paused" : ReadyStatus);
    }

    private void OnHotkeyPressed(HotkeyAction action)
    {
        if (_paused)
        {
            return;
        }

        if (action == HotkeyAction.Ask)
        {
            OpenAsk();
        }
        else
        {
            TranslateSelection();
        }
    }

    internal void OpenAsk()
    {
        var window = Windows.OfType<AskWindow>().FirstOrDefault();
        if (window is null)
        {
            window = new AskWindow();
            window.Show();
        }
        else if (window.WindowState == WindowState.Minimized)
        {
            window.WindowState = WindowState.Normal;
        }

        window.Activate();
        window.FocusInput();
    }

    private async void TranslateSelection()
    {
        if (_readingSelection)
        {
            return;
        }

        _readingSelection = true;
        try
        {
            var text = (await SelectionReader.ReadAsync())?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                _tray?.ShowInfo($"No selected text found. Select some text first, then press {Settings.Hotkey}.");
                return;
            }

            if (_popup is { IsPinned: false })
            {
                _popup.Close();
            }

            _popup = new PopupWindow(text);
            _popup.Closed += (sender, _) =>
            {
                if (ReferenceEquals(_popup, sender))
                {
                    _popup = null;
                }
            };
            _popup.ShowNearCursor();
        }
        catch (Exception ex)
        {
            Log.Error("Hotkey handling failed", ex);
            _tray?.ShowError(ex.Message);
        }
        finally
        {
            _readingSelection = false;
        }
    }

    internal void OpenReviewBook()
    {
        try
        {
            if (!File.Exists(Review.MarkdownFile))
            {
                Directory.CreateDirectory(Review.Directory);
                File.WriteAllText(Review.MarkdownFile, ReviewMarkdown.Render([], DateTimeOffset.Now));
            }

            Process.Start(new ProcessStartInfo(Review.MarkdownFile) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Log.Error("Open review book failed", ex);
            _tray?.ShowError($"Could not open the review book: {ex.Message}");
        }
    }

    private void OpenSettings()
    {
        var existing = Windows.OfType<SettingsWindow>().FirstOrDefault();
        if (existing is not null)
        {
            existing.Activate();
            return;
        }

        new SettingsWindow().Show();
    }
}
