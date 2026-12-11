using System.Collections.Concurrent;
using Avalonia;
using Avalonia.Threading;
using Jolish.Core;
using SharpHook;
using SharpHook.Data;
using SharpHook.Simulation;

namespace Jolish.Desktop;

internal enum HotkeyAction
{
    Translate,
    Ask,
}

/// <summary>
/// Global keyboard/mouse input via SharpHook (a low-level hook on Windows, an event tap on macOS):
/// matches and swallows the app's hotkeys, tracks the mouse position and held modifiers, and simulates the copy shortcut.
/// The hook sees every key press; only hotkey matches are acted on and nothing is recorded.
/// </summary>
internal sealed class GlobalInput : IDisposable
{
    private static readonly KeyCode[] ModifierKeys =
    [
        KeyCode.VcLeftControl, KeyCode.VcRightControl, KeyCode.VcLeftAlt, KeyCode.VcRightAlt,
        KeyCode.VcLeftShift, KeyCode.VcRightShift, KeyCode.VcLeftMeta, KeyCode.VcRightMeta,
    ];

    // Events are raised on the hook's own thread; suppression must be decided there, synchronously.
    private readonly SimpleGlobalHook _hook = new();
    private readonly EventSimulator _simulator = EventSimulator.Create("Jolish", simulationProvider: null);
    private readonly ConcurrentDictionary<HotkeyAction, (KeyCode Key, HotkeyModifiers Modifiers)> _hotkeys = new();
    private readonly ConcurrentDictionary<KeyCode, byte> _heldModifiers = new();
    // Written on the hook thread; a momentarily torn X/Y pair only nudges where the popup opens.
    private volatile int _mouseX;
    private volatile int _mouseY;
    private volatile bool _simulating;

    /// <summary>Raised on the UI thread.</summary>
    public event Action<HotkeyAction>? Pressed;

    public bool Paused { get; set; }

    /// <summary>Current pointer position in screen pixels.</summary>
    public PixelPoint MousePosition =>
        // The hook only knows positions it has seen move; ask Windows directly when possible.
        OperatingSystem.IsWindows() && GetCursorPos(out var p) ? new PixelPoint(p.X, p.Y) : new PixelPoint(_mouseX, _mouseY);

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Win32Point
    {
        public int X;
        public int Y;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Win32Point point);


    /// <summary>Starts the hook on a background thread. <paramref name="onFailed"/> runs if it can't start (e.g. macOS permission missing).</summary>
    public void Start(Action<Exception> onFailed)
    {
        _hook.KeyPressed += OnKeyPressed;
        _hook.KeyReleased += OnKeyReleased;
        _hook.MouseMoved += OnMouse;
        _hook.MouseDragged += OnMouse;
        _hook.RunAsync(GlobalHookType.All, true).ContinueWith(
            t => onFailed(t.Exception!.GetBaseException()),
            CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    public bool TrySetHotkey(HotkeyAction action, Hotkey hotkey)
    {
        if (!Enum.TryParse<KeyCode>("Vc" + hotkey.Key, ignoreCase: true, out var key))
        {
            return false;
        }

        _hotkeys[action] = (key, hotkey.Modifiers);
        return true;
    }

    public async Task WaitForModifiersReleasedAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (!_heldModifiers.IsEmpty && DateTime.UtcNow < deadline)
        {
            await Task.Delay(15);
        }
    }

    /// <summary>Simulates Ctrl+C (⌘C on macOS), first releasing any modifier still held from the hotkey.</summary>
    public void SimulateCopy()
    {
        _simulating = true;
        try
        {
            foreach (var key in _heldModifiers.Keys)
            {
                _simulator.SimulateKeyRelease(key);
            }

            var modifier = OperatingSystem.IsMacOS() ? KeyCode.VcLeftMeta : KeyCode.VcLeftControl;
            _simulator.SimulateKeyPress(modifier);
            _simulator.SimulateKeyPress(KeyCode.VcC);
            _simulator.SimulateKeyRelease(KeyCode.VcC);
            _simulator.SimulateKeyRelease(modifier);
        }
        finally
        {
            // The hook sees the simulated events slightly later, on its own thread.
            _ = Task.Delay(200).ContinueWith(_ => _simulating = false, TaskScheduler.Default);
        }
    }

    private void OnKeyPressed(object? sender, KeyboardHookEventArgs e)
    {
        var key = e.Data.KeyCode;
        if (ModifierKeys.Contains(key))
        {
            _heldModifiers[key] = 0;
            return;
        }

        // Injected input from other tools (automation, key remappers) may trigger hotkeys; only Jolish's own
        // simulated copy is ignored, so a hotkey such as Ctrl+C can't fire itself.
        if (Paused || (_simulating && e.RawEvent.Mask.HasFlag(EventMask.SimulatedEvent)))
        {
            return;
        }

        var modifiers = ToModifiers(e.RawEvent.Mask);
        foreach (var (action, hotkey) in _hotkeys)
        {
            if (hotkey.Key == key && hotkey.Modifiers == modifiers)
            {
                // Swallow it so the focused app doesn't also act on the key.
                e.SuppressEvent = true;
                Dispatcher.UIThread.Post(() => Pressed?.Invoke(action));
                return;
            }
        }
    }

    private void OnKeyReleased(object? sender, KeyboardHookEventArgs e)
    {
        if (ModifierKeys.Contains(e.Data.KeyCode))
        {
            _heldModifiers.TryRemove(e.Data.KeyCode, out _);
        }
    }

    private void OnMouse(object? sender, MouseHookEventArgs e)
    {
        _mouseX = e.Data.X;
        _mouseY = e.Data.Y;
    }

    private static HotkeyModifiers ToModifiers(EventMask mask)
    {
        var modifiers = HotkeyModifiers.None;
        if ((mask & EventMask.Ctrl) != 0) modifiers |= HotkeyModifiers.Ctrl;
        if ((mask & EventMask.Alt) != 0) modifiers |= HotkeyModifiers.Alt;
        if ((mask & EventMask.Shift) != 0) modifiers |= HotkeyModifiers.Shift;
        if ((mask & EventMask.Meta) != 0) modifiers |= HotkeyModifiers.Meta;
        return modifiers;
    }

    public void Dispose()
    {
        try
        {
            _hook.Dispose();
            _simulator.Dispose();
        }
        catch (Exception ex)
        {
            Log.Info($"Stopping the global hook failed: {ex.GetType().Name}");
        }
    }
}
