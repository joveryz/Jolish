using Avalonia.Input;

namespace Jolish.Desktop;

[Flags]
internal enum HotkeyModifiers
{
    None = 0,
    Ctrl = 1,
    Alt = 2,
    Shift = 4,
    /// <summary>Windows key on Windows, ⌘ Command on macOS.</summary>
    Meta = 8,
}

/// <summary>
/// A global hotkey such as "Ctrl+Alt+Q" — the same text format as the Windows app's settings.json.
/// Keys are letters, digits and F1–F24; at least Ctrl, Alt or Meta is required so it can't swallow normal typing.
/// </summary>
internal readonly record struct Hotkey(HotkeyModifiers Modifiers, string Key)
{
    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        string? key = null;
        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= HotkeyModifiers.Ctrl; break;
                case "alt" or "option" or "opt": modifiers |= HotkeyModifiers.Alt; break;
                case "shift": modifiers |= HotkeyModifiers.Shift; break;
                case "win" or "windows" or "cmd" or "command" or "meta": modifiers |= HotkeyModifiers.Meta; break;
                default:
                    var normalized = NormalizeKey(raw);
                    if (key is not null || normalized is null)
                    {
                        return false;
                    }

                    key = normalized;
                    break;
            }
        }

        if (key is null || (modifiers & (HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Meta)) == 0)
        {
            return false;
        }

        hotkey = new Hotkey(modifiers, key);
        return true;
    }

    /// <summary>The hotkey for a key press in a recording box, or null for a bare modifier / unsupported key.</summary>
    public static Hotkey? FromKeyPress(Avalonia.Input.Key key, KeyModifiers modifiers)
    {
        var name = key switch
        {
            >= Avalonia.Input.Key.A and <= Avalonia.Input.Key.Z => key.ToString(),
            >= Avalonia.Input.Key.D0 and <= Avalonia.Input.Key.D9 => ((int)(key - Avalonia.Input.Key.D0)).ToString(),
            >= Avalonia.Input.Key.F1 and <= Avalonia.Input.Key.F24 => key.ToString(),
            _ => null,
        };
        if (name is null)
        {
            return null;
        }

        var mods = HotkeyModifiers.None;
        if (modifiers.HasFlag(KeyModifiers.Control)) mods |= HotkeyModifiers.Ctrl;
        if (modifiers.HasFlag(KeyModifiers.Alt)) mods |= HotkeyModifiers.Alt;
        if (modifiers.HasFlag(KeyModifiers.Shift)) mods |= HotkeyModifiers.Shift;
        if (modifiers.HasFlag(KeyModifiers.Meta)) mods |= HotkeyModifiers.Meta;
        return new Hotkey(mods, name);
    }

    public bool IsValid => (Modifiers & (HotkeyModifiers.Ctrl | HotkeyModifiers.Alt | HotkeyModifiers.Meta)) != 0;

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Meta)) parts.Add(OperatingSystem.IsMacOS() ? "Cmd" : "Win");
        parts.Add(Key);
        return string.Join("+", parts);
    }

    private static string? NormalizeKey(string raw)
    {
        var upper = raw.ToUpperInvariant();
        if (upper.Length == 1 && (char.IsAsciiLetterUpper(upper[0]) || char.IsAsciiDigit(upper[0])))
        {
            return upper;
        }

        // "D1" is the WPF/Avalonia name for the 1 key.
        if (upper.Length == 2 && upper[0] == 'D' && char.IsAsciiDigit(upper[1]))
        {
            return upper[1..];
        }

        return upper.StartsWith('F') && int.TryParse(upper[1..], out var n) && n is >= 1 and <= 24 ? upper : null;
    }
}
