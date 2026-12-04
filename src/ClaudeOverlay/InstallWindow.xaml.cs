using System.IO;
using System.Windows;
using ClaudeOverlay.Core;

namespace ClaudeOverlay;

/// <summary>Shown when the downloaded exe is started from anywhere but its install folder.</summary>
public partial class InstallWindow : Window
{
    public InstallWindow()
    {
        InitializeComponent();
        Mascot.Show(MascotPose.Side, typing: false, handUp: true);
        Heading.Text = L("SeeClaudeCode'u kur", "Install SeeClaudeCode");
        VersionLabel.Text = $"{Installation.VersionText} · {L("Resmi ürün değildir", "Not an official product")}";
        Body.Text = L(
            $"Kurulum şunları yapar:\n• Programı {Installation.InstallDir} klasörüne kopyalar\n• Claude Code ayarlarına (settings.json, önce yedeklenir) hook'ları ekler; diğer hook'lara dokunmaz\n• Windows açılınca başlamasını sağlar\n\nKaldırmak için: saatin yanındaki maskot simgesi → Ayarlar → Kaldır.",
            $"Installing will:\n• Copy the program to {Installation.InstallDir}\n• Add hooks to your Claude Code settings (settings.json, backed up first) without touching other hooks\n• Start it when Windows starts\n\nTo remove it: mascot icon in the notification area → Settings → Uninstall.");
        InstallButton.Content = L("Kur", "Install");
        CancelButton.Content = L("Vazgeç", "Cancel");
        CancelButton.Click += (_, _) => Close();
        InstallButton.Click += (_, _) => DoInstall();
        MouseLeftButtonDown += (_, _) => DragMove();
    }

    private void DoInstall()
    {
        InstallButton.IsEnabled = false;
        try
        {
            Installation.Install();
            Close();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or System.ComponentModel.Win32Exception)
        {
            Error.Text = L("Kurulamadı: ", "Could not install: ") + ex.Message;
            Error.Visibility = Visibility.Visible;
            InstallButton.IsEnabled = true;
        }
    }

    private static string L(string turkish, string english) => Texts.Current == Texts.Turkish ? turkish : english;
}
