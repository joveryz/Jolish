using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Jolish.Core;

namespace Jolish.Desktop.UI;

public partial class SettingsWindow : Window
{
    private bool _saved;
    private bool _loaded;

    public SettingsWindow()
    {
        InitializeComponent();

        var settings = App.Current.Settings;
        ModelBox.Items.Add(new ComboBoxItem { Content = "(Default — chosen by Copilot)", Tag = "" });
        foreach (var model in App.Current.Copilot.Models)
        {
            ModelBox.Items.Add(new ComboBoxItem { Content = model.Display, Tag = model.Id });
        }

        if (!string.IsNullOrEmpty(settings.Model) && App.Current.Copilot.Models.All(m => m.Id != settings.Model))
        {
            ModelBox.Items.Add(new ComboBoxItem { Content = settings.Model, Tag = settings.Model });
        }

        ModelBox.SelectedItem = ModelBox.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (string?)i.Tag == (settings.Model ?? "")) ?? ModelBox.Items[0];
        if (!App.Current.Copilot.IsConnected)
        {
            ModelHint.Text = "Not connected to Copilot yet, so available models can't be listed. Reopen Settings once connected.";
        }

        HotkeyBox.Text = settings.Hotkey;
        AskHotkeyBox.Text = settings.AskHotkey;
        HotkeyHint.Text = $"Opens the Ask window. Click a box and press the key combination (must include Ctrl, Alt or {(OperatingSystem.IsMacOS() ? "Cmd" : "Win")}).";
        foreach (var box in new[] { HotkeyBox, AskHotkeyBox })
        {
            box.AddHandler(KeyDownEvent, Hotkey_KeyDown, RoutingStrategies.Tunnel);
        }

        ThemeBox.ItemsSource = Enum.GetValues<AppTheme>();
        ThemeBox.SelectedItem = settings.Theme;
        ReviewDirBox.Text = settings.ReviewDirectory;
        StartupBox.Content = OperatingSystem.IsWindows() ? "Start with Windows" : "Start at login";
        StartupBox.IsChecked = settings.StartWithWindows;
        PromptEnToZhBox.Text = settings.EffectiveEnToZh;
        PromptZhToEnBox.Text = settings.EffectiveZhToEn;
        PromptPolishBox.Text = settings.EffectivePolish;
        PromptAskBox.Text = settings.EffectiveAsk;

        // The theme previews live; put it back if the window closes without saving.
        Closed += (_, _) =>
        {
            if (!_saved)
            {
                App.ApplyTheme(App.Current.Settings.Theme);
            }
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
            }
        };
        _loaded = true;
    }

    private void ThemeBox_SelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (_loaded && ThemeBox.SelectedItem is AppTheme theme)
        {
            App.ApplyTheme(theme);
        }
    }

    private void Hotkey_KeyDown(object? sender, KeyEventArgs e)
    {
        e.Handled = true;
        if (e.Key is Key.Tab or Key.Escape or Key.Enter)
        {
            return;
        }

        if (Hotkey.FromKeyPress(e.Key, e.KeyModifiers) is not { } hotkey)
        {
            return; // a bare modifier or an unsupported key
        }

        if (hotkey.IsValid)
        {
            ((TextBox)sender!).Text = hotkey.ToString();
            ErrorText.Text = "";
        }
        else
        {
            ErrorText.Text = $"The hotkey must include Ctrl, Alt or {(OperatingSystem.IsMacOS() ? "Cmd" : "Win")}.";
        }
    }

    private async void Browse_Click(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { AllowMultiple = false, Title = "Review book folder" });
        if (folders.FirstOrDefault()?.TryGetLocalPath() is { } path)
        {
            ReviewDirBox.Text = path;
        }
    }

    private void ResetPrompts_Click(object? sender, RoutedEventArgs e)
    {
        PromptEnToZhBox.Text = Prompts.EnToZh;
        PromptZhToEnBox.Text = Prompts.ZhToEn;
        PromptPolishBox.Text = Prompts.Polish;
        PromptAskBox.Text = Prompts.Ask;
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        var app = App.Current;
        var reviewDir = ReviewDirBox.Text?.Trim() ?? "";
        if (reviewDir.Length == 0 || !Path.IsPathFullyQualified(reviewDir))
        {
            ErrorText.Text = "The review book folder must be a full path.";
            return;
        }

        if (!Hotkey.TryParse(HotkeyBox.Text, out var translate) || !Hotkey.TryParse(AskHotkeyBox.Text, out var ask))
        {
            ErrorText.Text = "Invalid hotkey.";
            return;
        }

        if (translate == ask)
        {
            ErrorText.Text = "The translate and ask hotkeys must be different.";
            return;
        }

        var updated = app.Settings.Clone();
        updated.Model = ModelBox.SelectedItem is ComboBoxItem { Tag: string { Length: > 0 } id } ? id : null;
        updated.Hotkey = translate.ToString();
        updated.AskHotkey = ask.ToString();
        updated.Theme = ThemeBox.SelectedItem is AppTheme theme ? theme : AppTheme.System;
        updated.ReviewDirectory = reviewDir;
        updated.StartWithWindows = StartupBox.IsChecked == true;
        // Store null when unchanged so future default-prompt improvements still apply.
        updated.PromptEnToZh = NullIfDefault(PromptEnToZhBox.Text, Prompts.EnToZh);
        updated.PromptZhToEn = NullIfDefault(PromptZhToEnBox.Text, Prompts.ZhToEn);
        updated.PromptPolish = NullIfDefault(PromptPolishBox.Text, Prompts.Polish);
        updated.PromptAsk = NullIfDefault(PromptAskBox.Text, Prompts.Ask);

        try
        {
            app.ApplySettings(updated);
            _saved = true;
            Close();
        }
        catch (Exception ex)
        {
            Log.Error("Save settings failed", ex);
            ErrorText.Text = $"Could not save: {ex.Message}";
        }
    }

    private static string? NullIfDefault(string? value, string defaultValue) =>
        string.IsNullOrWhiteSpace(value) || value.ReplaceLineEndings() == defaultValue.ReplaceLineEndings() ? null : value;
}
