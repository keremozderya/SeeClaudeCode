using System.IO;

namespace ClaudeOverlay;

/// <summary>The "start with Windows" shortcut in the user's Startup folder.</summary>
public static class StartupShortcut
{
    private static string PathOfLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "SeeClaudeCode.lnk");

    public static bool Exists => File.Exists(PathOfLink);

    public static void Set(bool enabled)
    {
        try
        {
            if (!enabled)
            {
                File.Delete(PathOfLink);
                return;
            }
            var exe = Environment.ProcessPath!;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            var link = shell.CreateShortcut(PathOfLink);
            link.TargetPath = exe;
            link.WorkingDirectory = Path.GetDirectoryName(exe);
            link.Description = "SeeClaudeCode";
            link.Save();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
        {
            // The switch simply shows the real state next time the window opens.
        }
    }
}
