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

        _tray = new TrayIcon(OpenReviewBook, OpenSettings, () => _ = ConnectAsync(), SetPaused, () => Shutdown());
        _hotkey = new HotkeyService();
        _hotkey.Pressed += OnHotkeyPressed;
        if (!RegisterHotkey(Settings.Hotkey, out var error))
        {
            _tray.ShowError(error);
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
            _tray?.SetStatus($"Ready · {Settings.Hotkey}");
        }
        catch (Exception ex)
        {
            Log.Error("Copilot connect failed", ex);
            _tray?.SetStatus("Not connected to Copilot");
            _tray?.ShowError(CopilotService.Describe(ex));
        }
    }

    internal bool RegisterHotkey(string hotkey, out string error)
    {
        error = "";
        if (!HotkeyGesture.TryParse(hotkey, out var gesture))
        {
            error = $"Invalid hotkey: {hotkey}";
            return false;
        }

        if (!_hotkey!.Register(gesture))
        {
            error = $"Could not register hotkey {gesture}; another app may be using it. Pick a different one in Settings.";
            return false;
        }

        return true;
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
            _tray?.SetStatus($"Ready · {Settings.Hotkey}");
        }
    }

    private void SetPaused(bool paused)
    {
        _paused = paused;
        _tray?.SetStatus(paused ? "Paused" : $"Ready · {Settings.Hotkey}");
    }

    private async void OnHotkeyPressed()
    {
        if (_paused || _readingSelection)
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
