using System.Diagnostics;
using System.IO;
using System.Reflection;
using ClaudeOverlay.Core;

namespace ClaudeOverlay;

/// <summary>
/// Where SeeClaudeCode lives and how the downloaded exe installs and removes itself.
/// Not under AppData: when started from a packaged app (e.g. the Claude desktop app) Windows redirects
/// new AppData folders into the package, where the Startup shortcut cannot reach them at logon.
/// </summary>
public static class Installation
{
    /// <summary>Passed to the installed copy started right after installing, so it says hello.</summary>
    public const string InstalledArgument = "--installed";

    public static string InstallDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "SeeClaudeCode");

    public static string ExePath { get; } = Path.Combine(InstallDir, "SeeClaudeCode.exe");

    public static string ClaudeSettingsPath { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");

    public static string RunningExe => Environment.ProcessPath!;

    public static bool IsInstalledCopy =>
        string.Equals(Path.GetFullPath(RunningExe), Path.GetFullPath(ExePath), StringComparison.OrdinalIgnoreCase);

    /// <summary>Started from a build folder (dotnet run / bin\Debug): never offer to install or update.</summary>
    public static bool IsDevBuild => RunningExe.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase);

    public static Version Version { get; } = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    public static string VersionText => $"v{Version.Major}.{Version.Minor}.{Version.Build}";

    /// <summary>Copies this exe into place, adds the hooks and the logon shortcut, and starts the installed copy.</summary>
    public static void Install()
    {
        StopOtherInstances();
        Directory.CreateDirectory(InstallDir);
        File.Copy(RunningExe, ExePath, overwrite: true);
        HooksInstaller.InstallFile(ClaudeSettingsPath);
        StartupShortcut.Set(true, ExePath);
        Process.Start(new ProcessStartInfo(ExePath, InstalledArgument) { UseShellExecute = true, WorkingDirectory = InstallDir });
    }

    /// <summary>Removes the hooks and the logon shortcut, and deletes the program folder once this process has exited.</summary>
    public static void Uninstall()
    {
        HooksInstaller.UninstallFile(ClaudeSettingsPath);
        StartupShortcut.Set(false);
        Process.Start(new ProcessStartInfo("cmd.exe",
            $"/c timeout /t 3 /nobreak >nul & rmdir /s /q \"{InstallDir}\"")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
        });
    }

    private static void StopOtherInstances()
    {
        var me = Environment.ProcessId;
        foreach (var name in new[] { "SeeClaudeCode", "ClaudeOverlay" })
        {
            foreach (var p in Process.GetProcessesByName(name).Where(p => p.Id != me))
            {
                try
                {
                    p.Kill();
                    p.WaitForExit(5000);
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
    }
}
