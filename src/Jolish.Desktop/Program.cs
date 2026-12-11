using Avalonia;

namespace Jolish.Desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        using var singleInstance = new Mutex(true, "Jolish.Desktop.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            // Another instance owns the tray icon and the hotkeys.
            return 0;
        }

        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }

    // Also used by the Avalonia previewer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Menu-bar app on macOS (Info.plist LSUIElement does the same for the .app bundle).
            .With(new MacOSPlatformOptions { ShowInDock = false })
            .LogToTrace();
}
