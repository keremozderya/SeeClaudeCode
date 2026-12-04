using ClaudeOverlay.Core;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace ClaudeOverlay;

/// <summary>Notification-area icon with settings, reset-position and quit menu items. The icon is drawn from the mascot pixels.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Drawing.Icon _image;
    private readonly Forms.ToolStripItem _settings, _reset, _exit;

    public TrayIcon(Action onSettings, Action onResetPosition, Action onExit)
    {
        _image = CreateMascotIcon();
        var menu = new Forms.ContextMenuStrip();
        _settings = menu.Items.Add("", null, (_, _) => onSettings());
        _reset = menu.Items.Add("", null, (_, _) => onResetPosition());
        _exit = menu.Items.Add("", null, (_, _) => onExit());
        UpdateTexts();
        _icon = new Forms.NotifyIcon
        {
            Icon = _image,
            Text = "SeeClaudeCode",
            ContextMenuStrip = menu,
            Visible = true,
        };
    }

    public void ShowBalloon(string title, string text) => _icon.ShowBalloonTip(5000, title, text, Forms.ToolTipIcon.Info);

    /// <summary>Relabels the menu in the current language.</summary>
    public void UpdateTexts()
    {
        _settings.Text = Texts.Current.Settings;
        _reset.Text = Texts.Current.ResetPosition;
        _exit.Text = Texts.Current.Exit;
    }

    private static Drawing.Icon CreateMascotIcon()
    {
        const int size = 32;
        const float scale = size / 18f;
        using var bmp = new Drawing.Bitmap(size, size);
        using (var g = Drawing.Graphics.FromImage(bmp))
        {
            g.Clear(Drawing.Color.Transparent);
            var c = MascotView.Orange;
            using var brush = new Drawing.SolidBrush(Drawing.Color.FromArgb(c.R, c.G, c.B));
            var top = (size - 10 * scale) / 2;
            foreach (var (x, y) in MascotView.MascotCells(false, false))
                g.FillRectangle(brush, x * scale, top + y * scale, scale + 0.5f, scale + 0.5f);
        }
        var handle = bmp.GetHicon();
        try
        {
            return (Drawing.Icon)Drawing.Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
        _image.Dispose();
    }
}
