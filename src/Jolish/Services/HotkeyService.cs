using System.Windows.Input;
using System.Windows.Interop;

namespace Jolish.Services;

internal readonly record struct HotkeyGesture(ModifierKeys Modifiers, Key Key)
{
    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var modifiers = ModifierKeys.None;
        Key? key = null;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= ModifierKeys.Control; break;
                case "alt": modifiers |= ModifierKeys.Alt; break;
                case "shift": modifiers |= ModifierKeys.Shift; break;
                case "win" or "windows": modifiers |= ModifierKeys.Windows; break;
                default:
                    var name = raw.Length == 1 && char.IsDigit(raw[0]) ? "D" + raw : raw;
                    if (key is not null || !Enum.TryParse<Key>(name, ignoreCase: true, out var k) || IsModifierKey(k))
                    {
                        return false;
                    }

                    key = k;
                    break;
            }
        }

        // Require a real modifier so the hotkey can't swallow normal typing.
        if (key is null || (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
        {
            return false;
        }

        gesture = new HotkeyGesture(modifiers, key.Value);
        return true;
    }

    public static bool IsModifierKey(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System;

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        var keyName = Key.ToString();
        parts.Add(keyName.Length == 2 && keyName[0] == 'D' && char.IsDigit(keyName[1]) ? keyName[1..] : keyName);
        return string.Join("+", parts);
    }
}

internal enum HotkeyAction
{
    Translate = 1,
    Ask = 2,
}

/// <summary>Global hotkeys via Win32 RegisterHotKey on a message-only window.</summary>
internal sealed class HotkeyService : IDisposable
{
    private const int BaseId = 0x4A4F; // "JO"
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    private readonly HwndSource _source;
    private readonly HashSet<HotkeyAction> _registered = [];

    public HotkeyService()
    {
        _source = new HwndSource(new HwndSourceParameters("JolishHotkeySink") { ParentWindow = HWND_MESSAGE, WindowStyle = 0 });
        _source.AddHook(WndProc);
    }

    public event Action<HotkeyAction>? Pressed;

    public bool Register(HotkeyAction action, HotkeyGesture gesture)
    {
        Unregister(action);
        uint mods = NativeMethods.MOD_NOREPEAT;
        if (gesture.Modifiers.HasFlag(ModifierKeys.Control)) mods |= NativeMethods.MOD_CONTROL;
        if (gesture.Modifiers.HasFlag(ModifierKeys.Alt)) mods |= NativeMethods.MOD_ALT;
        if (gesture.Modifiers.HasFlag(ModifierKeys.Shift)) mods |= NativeMethods.MOD_SHIFT;
        if (gesture.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= NativeMethods.MOD_WIN;

        if (!NativeMethods.RegisterHotKey(_source.Handle, BaseId + (int)action, mods, (uint)KeyInterop.VirtualKeyFromKey(gesture.Key)))
        {
            return false;
        }

        _registered.Add(action);
        return true;
    }

    public void Unregister(HotkeyAction action)
    {
        if (_registered.Remove(action))
        {
            NativeMethods.UnregisterHotKey(_source.Handle, BaseId + (int)action);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && _registered.Contains((HotkeyAction)(wParam.ToInt32() - BaseId)))
        {
            handled = true;
            Pressed?.Invoke((HotkeyAction)(wParam.ToInt32() - BaseId));
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        foreach (var action in _registered.ToList())
        {
            Unregister(action);
        }

        _source.RemoveHook(WndProc);
        _source.Dispose();
    }
}