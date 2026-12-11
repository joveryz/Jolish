using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Jolish.Core;
using Jolish.Services;
using Microsoft.Win32;

namespace Jolish.UI;

public partial class SettingsWindow : Window
{
    private static readonly ModelOption DefaultModel = new("", "(Default — chosen by Copilot)");
    private bool _saved;

    public SettingsWindow()
    {
        InitializeComponent();

        var settings = App.Current.Settings;
        var models = new List<ModelOption> { DefaultModel };
        models.AddRange(App.Current.Copilot.Models);
        if (!string.IsNullOrEmpty(settings.Model) && models.All(m => m.Id != settings.Model))
        {
            models.Add(new ModelOption(settings.Model, settings.Model));
        }

        if (!App.Current.Copilot.IsConnected)
        {
            ModelHint.Text = "Not connected to Copilot yet, so available models can't be listed. Reopen Settings once connected.";
        }

        ModelBox.ItemsSource = models;
        ModelBox.SelectedItem = models.FirstOrDefault(m => m.Id == (settings.Model ?? "")) ?? DefaultModel;
        HotkeyBox.Text = settings.Hotkey;
        AskHotkeyBox.Text = settings.AskHotkey;
        ThemeBox.ItemsSource = Enum.GetValues<AppTheme>();
        ThemeBox.SelectedItem = settings.Theme;
        ReviewDirBox.Text = settings.ReviewDirectory;
        StartupBox.IsChecked = settings.StartWithWindows;
        PromptEnToZhBox.Text = settings.EffectiveEnToZh;
        PromptZhToEnBox.Text = settings.EffectiveZhToEn;
        PromptPolishBox.Text = settings.EffectivePolish;
        PromptAskBox.Text = settings.EffectiveAsk;

        // The theme previews live; put it back if the user cancels.
        Closed += (_, _) =>
        {
            if (!_saved)
            {
                ThemeManager.Apply(App.Current.Settings.Theme);
            }
        };
    }

    private void ThemeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (IsLoaded && ThemeBox.SelectedItem is AppTheme theme)
        {
            ThemeManager.Apply(theme);
        }
    }

    private void HotkeyBox_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var box = (TextBox)sender;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (HotkeyGesture.IsModifierKey(key) || key is Key.Tab or Key.Escape or Key.Enter)
        {
            return;
        }

        var text = new HotkeyGesture(Keyboard.Modifiers, key).ToString();
        if (HotkeyGesture.TryParse(text, out _))
        {
            box.Text = text;
            ErrorText.Text = "";
        }
        else
        {
            ErrorText.Text = "The hotkey must include Ctrl, Alt or Win.";
        }
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { InitialDirectory = Directory.Exists(ReviewDirBox.Text) ? ReviewDirBox.Text : null };
        if (dialog.ShowDialog(this) == true)
        {
            ReviewDirBox.Text = dialog.FolderName;
        }
    }

    // IsCancel only closes windows opened with ShowDialog; Settings is modeless, so close explicitly (Esc too).
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void ResetPrompts_Click(object sender, RoutedEventArgs e)
    {
        PromptEnToZhBox.Text = Prompts.EnToZh;
        PromptZhToEnBox.Text = Prompts.ZhToEn;
        PromptPolishBox.Text = Prompts.Polish;
        PromptAskBox.Text = Prompts.Ask;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var app = App.Current;
        var reviewDir = ReviewDirBox.Text.Trim();
        if (reviewDir.Length == 0 || !Path.IsPathFullyQualified(reviewDir))
        {
            ErrorText.Text = "The review book folder must be a full path.";
            return;
        }

        var hotkeysChanged = HotkeyBox.Text != app.Settings.Hotkey || AskHotkeyBox.Text != app.Settings.AskHotkey;
        if (hotkeysChanged && !app.TryChangeHotkeys(HotkeyBox.Text, AskHotkeyBox.Text, out var hotkeyError))
        {
            ErrorText.Text = hotkeyError;
            return;
        }

        var updated = app.Settings.Clone();
        updated.Model = ModelBox.SelectedItem is ModelOption { Id.Length: > 0 } m ? m.Id : null;
        updated.Hotkey = HotkeyBox.Text;
        updated.AskHotkey = AskHotkeyBox.Text;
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

    private static string? NullIfDefault(string value, string defaultValue) =>
        string.IsNullOrWhiteSpace(value) || value.ReplaceLineEndings() == defaultValue.ReplaceLineEndings() ? null : value;
}
