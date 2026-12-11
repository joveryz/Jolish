using System.Windows;
using System.Windows.Automation;
using Jolish.Core;

namespace Jolish.Services;

/// <summary>
/// Reads the selected text of the foreground app: UI Automation first (doesn't touch the clipboard),
/// then falls back to simulating Ctrl+C and restoring the previous clipboard contents.
/// Must be called on the UI (STA) thread.
/// </summary>
internal static class SelectionReader
{
    private static readonly TimeSpan UiaTimeout = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan ModifierReleaseTimeout = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan CopyTimeout = TimeSpan.FromMilliseconds(600);

    public static async Task<string?> ReadAsync()
    {
        var uiaTask = Task.Run(TryReadViaUiAutomation);
        if (await Task.WhenAny(uiaTask, Task.Delay(UiaTimeout)) == uiaTask && !string.IsNullOrWhiteSpace(uiaTask.Result))
        {
            return uiaTask.Result;
        }

        return await ReadViaClipboardAsync();
    }

    private static string? TryReadViaUiAutomation()
    {
        try
        {
            var focused = AutomationElement.FocusedElement;
            if (focused?.TryGetCurrentPattern(TextPattern.Pattern, out var pattern) == true)
            {
                var ranges = ((TextPattern)pattern).GetSelection();
                var text = string.Concat(ranges.Select(r => r.GetText(-1)));
                return string.IsNullOrWhiteSpace(text) ? null : text;
            }
        }
        catch (Exception ex)
        {
            // Many apps don't implement TextPattern properly; the clipboard fallback covers them.
            Log.Info($"UIA selection read failed: {ex.GetType().Name}");
        }

        return null;
    }

    private static async Task<string?> ReadViaClipboardAsync()
    {
        // The user is still holding the hotkey modifiers; sending Ctrl+C now would arrive as e.g. Ctrl+Alt+C.
        await WaitForModifiersReleasedAsync();

        var backup = BackupClipboard();
        var sequence = NativeMethods.GetClipboardSequenceNumber();
        NativeMethods.SendKeys(
            (NativeMethods.VK_CONTROL, false), (NativeMethods.VK_C, false),
            (NativeMethods.VK_C, true), (NativeMethods.VK_CONTROL, true));

        var deadline = DateTime.UtcNow + CopyTimeout;
        while (NativeMethods.GetClipboardSequenceNumber() == sequence && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        if (NativeMethods.GetClipboardSequenceNumber() == sequence)
        {
            return null; // Nothing was selected / app ignored Ctrl+C.
        }

        await Task.Delay(30); // Some apps update the clipboard in several steps.
        string? text = null;
        await RetryClipboardAsync(() => text = Clipboard.ContainsText() ? Clipboard.GetText() : null);
        await RetryClipboardAsync(() => RestoreClipboard(backup));
        return text;
    }

    private static async Task WaitForModifiersReleasedAsync()
    {
        ushort[] modifiers = [NativeMethods.VK_CONTROL, NativeMethods.VK_MENU, NativeMethods.VK_SHIFT, NativeMethods.VK_LWIN, NativeMethods.VK_RWIN];
        var deadline = DateTime.UtcNow + ModifierReleaseTimeout;
        while (modifiers.Any(NativeMethods.IsKeyDown) && DateTime.UtcNow < deadline)
        {
            await Task.Delay(15);
        }

        var stillDown = modifiers.Where(NativeMethods.IsKeyDown).Select(vk => (vk, true)).ToArray();
        if (stillDown.Length > 0)
        {
            NativeMethods.SendKeys(stillDown);
        }
    }

    private static DataObject? BackupClipboard()
    {
        try
        {
            var source = Clipboard.GetDataObject();
            if (source is null)
            {
                return null;
            }

            var copy = new DataObject();
            foreach (var format in source.GetFormats(autoConvert: false))
            {
                try
                {
                    if (source.GetData(format, autoConvert: false) is { } data)
                    {
                        copy.SetData(format, data, autoConvert: false);
                    }
                }
                catch
                {
                    // Some private formats can't be read back; skip them.
                }
            }

            return copy;
        }
        catch (Exception ex)
        {
            Log.Info($"Clipboard backup failed: {ex.GetType().Name}");
            return null;
        }
    }

    private static void RestoreClipboard(DataObject? backup)
    {
        if (backup is null || backup.GetFormats(autoConvert: false).Length == 0)
        {
            Clipboard.Clear();
        }
        else
        {
            Clipboard.SetDataObject(backup, copy: true);
        }
    }

    /// <summary>The clipboard is a shared resource; another process may briefly hold it open.</summary>
    internal static async Task RetryClipboardAsync(Action action)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (System.Runtime.InteropServices.COMException) when (attempt < 5)
            {
                await Task.Delay(40);
            }
            catch (Exception ex)
            {
                Log.Info($"Clipboard operation failed: {ex.GetType().Name}");
                return;
            }
        }
    }
}
