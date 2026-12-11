using Avalonia.Controls;
using Avalonia.Input.Platform;
using Jolish.Core;

namespace Jolish.Desktop;

/// <summary>
/// Reads the selected text of the focused app by simulating the copy shortcut, then restores the clipboard.
/// Cross-platform, so it only backs up and restores plain text: non-text clipboard content (e.g. an image) is lost
/// when the hotkey is used.
/// </summary>
internal static class SelectionReader
{
    private static readonly TimeSpan ModifierReleaseTimeout = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan CopyTimeout = TimeSpan.FromMilliseconds(600);

    // A tray app has no window most of the time; Avalonia's clipboard hangs off a TopLevel, so keep a hidden one.
    private static Window? _clipboardHost;

    public static IClipboard Clipboard =>
        (_clipboardHost ??= new Window { ShowInTaskbar = false }).Clipboard
        ?? throw new InvalidOperationException("The clipboard is not available.");

    /// <summary>Must be called on the UI thread.</summary>
    public static async Task<string?> ReadAsync(GlobalInput input)
    {
        // The user is still holding the hotkey's modifiers; a copy sent now would arrive as e.g. Ctrl+Alt+C.
        await input.WaitForModifiersReleasedAsync(ModifierReleaseTimeout);

        var clipboard = Clipboard;
        string? backup = null;
        try
        {
            backup = await clipboard.TryGetTextAsync();
        }
        catch (Exception ex)
        {
            Log.Info($"Clipboard backup failed: {ex.GetType().Name}");
        }

        string? text = null;
        try
        {
            // Clear first so a change can be detected without platform-specific clipboard sequence numbers.
            await clipboard.ClearAsync();
            input.SimulateCopy();
            var deadline = DateTime.UtcNow + CopyTimeout;
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(30);
                text = await clipboard.TryGetTextAsync();
                if (!string.IsNullOrEmpty(text))
                {
                    break;
                }
            }
        }
        finally
        {
            try
            {
                if (backup is null)
                {
                    await clipboard.ClearAsync();
                }
                else
                {
                    await clipboard.SetTextAsync(backup);
                }
            }
            catch (Exception ex)
            {
                Log.Info($"Clipboard restore failed: {ex.GetType().Name}");
            }
        }

        return string.IsNullOrWhiteSpace(text) ? null : text;
    }
}
