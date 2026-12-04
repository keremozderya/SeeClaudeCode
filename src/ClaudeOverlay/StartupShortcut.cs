using System.IO;

namespace ClaudeOverlay;

/// <summary>The "start with Windows" shortcut in the user's Startup folder.</summary>
public static class StartupShortcut
{
    private static string PathOfLink =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "SeeClaudeCode.lnk");

    public const string StartupArgument = "--startup";

    public static bool Exists => File.Exists(PathOfLink);

    /// <param name="exePath">Program the shortcut starts; defaults to the running exe.</param>
    public static void Set(bool enabled, string? exePath = null)
    {
        try
        {
            if (!enabled)
            {
                File.Delete(PathOfLink);
                return;
            }
            var exe = exePath ?? Environment.ProcessPath!;
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            var link = shell.CreateShortcut(PathOfLink);
            link.TargetPath = exe;
            link.Arguments = StartupArgument; // so a logon start can say hello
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
