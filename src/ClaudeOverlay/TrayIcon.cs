using ClaudeOverlay.Core;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace ClaudeOverlay;

/// <summary>Notification-area icon with reset-position and quit menu items. The icon is drawn from the mascot pixels.</summary>
public sealed class TrayIcon : IDisposable
{
    private readonly Forms.NotifyIcon _icon;
    private readonly Drawing.Icon _image;

    public TrayIcon(Action onResetPosition, Action onExit)
    {
        _image = CreateMascotIcon();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(Texts.Current.ResetPosition, null, (_, _) => onResetPosition());
        menu.Items.Add(Texts.Current.Exit, null, (_, _) => onExit());
        _icon = new Forms.NotifyIcon
        {
            Icon = _image,
            Text = "SeeClaudeCode",
            ContextMenuStrip = menu,
            Visible = true,
        };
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
