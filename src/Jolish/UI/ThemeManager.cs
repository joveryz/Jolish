#pragma warning disable WPF0001 // Application.ThemeMode (Fluent) may be marked experimental.

using System.Windows;
using Jolish.Core;
using Microsoft.Win32;

namespace Jolish.UI;

/// <summary>
/// Applies light/dark: Fluent ThemeMode styles the standard controls, and our own palette
/// (UI/Themes/*.xaml) colors the custom popup. "System" follows the Windows app theme live.
/// </summary>
internal static class ThemeManager
{
    private const string PersonalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static AppTheme _mode = AppTheme.System;
    private static ResourceDictionary? _palette;
    private static bool _listening;

    public static bool IsDark { get; private set; }

    public static void Apply(AppTheme mode)
    {
        _mode = mode;
        if (!_listening)
        {
            SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
            _listening = true;
        }

        IsDark = mode switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => SystemUsesDarkTheme(),
        };

        var app = Application.Current;
        // Set Light/Dark explicitly (not ThemeMode.System) so Fluent and our palette can never disagree.
        app.ThemeMode = IsDark ? ThemeMode.Dark : ThemeMode.Light;

        var palette = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Jolish;component/UI/Themes/{(IsDark ? "Dark" : "Light")}.xaml"),
        };
        if (_palette is not null)
        {
            app.Resources.MergedDictionaries.Remove(_palette);
        }

        app.Resources.MergedDictionaries.Add(palette);
        _palette = palette;
    }

    public static void Shutdown()
    {
        if (_listening)
        {
            // SystemEvents holds a static reference; detach to avoid a leak.
            SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
            _listening = false;
        }
    }

    private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        // Raised on a SystemEvents thread.
        if (e.Category == UserPreferenceCategory.General && _mode == AppTheme.System)
        {
            Application.Current?.Dispatcher.BeginInvoke(() =>
            {
                if (SystemUsesDarkTheme() != IsDark)
                {
                    Apply(AppTheme.System);
                }
            });
        }
    }

    private static bool SystemUsesDarkTheme()
    {
        using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKey);
        return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
    }
}
