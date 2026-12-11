using System.Runtime.Versioning;
using Jolish.Core;

namespace Jolish.Desktop;

/// <summary>Start at login: the Run registry key on Windows, a LaunchAgent on macOS.</summary>
internal static class StartupRegistration
{
    private const string WindowsRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "Jolish";
    private const string MacLabel = "io.jolish.desktop";

    public static void Apply(bool enabled)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                ApplyWindows(enabled);
            }
            else if (OperatingSystem.IsMacOS())
            {
                ApplyMac(enabled);
            }
        }
        catch (Exception ex)
        {
            Log.Error("Updating start-at-login failed", ex);
        }
    }

    [SupportedOSPlatform("windows")]
    private static void ApplyWindows(bool enabled)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(WindowsRunKey, writable: true);
        if (key is null)
        {
            return;
        }

        if (enabled && Environment.ProcessPath is { } exe)
        {
            key.SetValue(Name, $"\"{exe}\"");
        }
        else
        {
            key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }

    private static void ApplyMac(bool enabled)
    {
        var plist = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents", $"{MacLabel}.plist");
        if (!enabled || Environment.ProcessPath is not { } exe)
        {
            File.Delete(plist);
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(plist)!);
        File.WriteAllText(plist, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
                <key>Label</key><string>{MacLabel}</string>
                <key>ProgramArguments</key><array><string>{System.Security.SecurityElement.Escape(exe)}</string></array>
                <key>RunAtLoad</key><true/>
            </dict>
            </plist>
            """);
    }
}
