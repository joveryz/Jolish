using Avalonia;
using Avalonia.Media;

namespace Jolish.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        using var singleInstance = new Mutex(true, "Jolish.Desktop.SingleInstance", out var isFirst);
        // A second instance only shows a notice; the first one owns the tray icon and the hotkeys.
        App.AlreadyRunning = !isFirst;

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }

    // Also used by the Avalonia previewer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Menu-bar app on macOS (Info.plist LSUIElement does the same for the .app bundle).
            .With(new MacOSPlatformOptions { ShowInDock = false })
            .With(Fonts)
            .LogToTrace();

    /// <summary>
    /// Comma-separated FontFamily names are not a per-character fallback chain, so without this the OS
    /// picks the CJK font (often a Japanese one on Windows: centered punctuation, no bold).
    /// </summary>
    internal static FontManagerOptions Fonts => new()
    {
        FontFallbacks =
        [
            new FontFallback { FontFamily = new FontFamily("PingFang SC") },
            new FontFallback { FontFamily = new FontFamily("Microsoft YaHei UI") },
        ],
    };
}
