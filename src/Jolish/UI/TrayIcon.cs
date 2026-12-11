using System.Drawing;
using System.Windows.Forms;
using Jolish.Services;

namespace Jolish.UI;

internal sealed class TrayIcon : IDisposable
{
    private readonly NotifyIcon _icon;
    private readonly Icon _image;

    public TrayIcon(Action openAsk, Action openReview, Action openReviewMarkdown, Action openSettings, Action reconnect, Action<bool> setPaused, Action exit)
    {
        _image = LoadCatIcon();
        var menu = new ContextMenuStrip();
        menu.Items.Add("Ask…", null, (_, _) => openAsk());
        menu.Items.Add("Review…", null, (_, _) => openReview());
        menu.Items.Add("Open review.md", null, (_, _) => openReviewMarkdown());
        menu.Items.Add("Settings…", null, (_, _) => openSettings());
        var pause = new ToolStripMenuItem("Pause hotkey") { CheckOnClick = true };
        pause.CheckedChanged += (_, _) => setPaused(pause.Checked);
        menu.Items.Add(pause);
        menu.Items.Add("Reconnect to Copilot", null, (_, _) => reconnect());
        menu.Items.Add("Copy sign-in command", null, (_, _) =>
        {
            Clipboard.SetText(CopilotService.LoginCommand);
            ShowInfo("Sign-in command copied. Run it in PowerShell, then click \"Reconnect to Copilot\".");
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => exit());

        _icon = new NotifyIcon { Icon = _image, Text = "Jolish", ContextMenuStrip = menu, Visible = true };
        _icon.DoubleClick += (_, _) => openReview();
    }

    public void SetStatus(string status)
    {
        var text = $"Jolish · {status}";
        _icon.Text = text.Length > 120 ? text[..120] : text;
    }

    public void ShowInfo(string message) => _icon.ShowBalloonTip(3000, "Jolish", message, ToolTipIcon.Info);

    public void ShowError(string message) => _icon.ShowBalloonTip(6000, "Jolish", message, ToolTipIcon.Warning);

    /// <summary>JoJo: the Fluent Emoji cat (Assets\jolish.ico), at the size the tray asks for.</summary>
    private static Icon LoadCatIcon()
    {
        var resource = System.Windows.Application.GetResourceStream(new Uri("pack://application:,,,/Jolish;component/Assets/jolish.ico"))
                       ?? throw new InvalidOperationException("Missing Assets/jolish.ico resource.");
        using var stream = resource.Stream;
        return new Icon(stream, SystemInformation.SmallIconSize);
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
    }
}
