using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using ClaudeOverlay.Core;

namespace ClaudeOverlay;

/// <summary>
/// Brings a chat to the front when its notification is clicked.
/// Desktop-app chats open through the app's own link (claude://code/continue?session=local_…); the
/// local id is looked up in the app's log, which records which CLI session each chat runs. Terminal
/// chats bring their terminal window forward, found by walking up from the Claude process.
/// </summary>
public static class ChatOpener
{
    // Where the Claude desktop app writes its log (plain install, and Store/MSIX install).
    private static readonly string[] DesktopLogs =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Claude", "logs", "main.log"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                     "Packages", "Claude_pzs8sxrjxfjjc", "LocalCache", "Local", "Claude", "logs", "main.log"),
    ];

    /// <returns>True when something was brought to the front.</returns>
    public static bool Open(SessionInfo session)
    {
        try
        {
            if (FindDesktopChat(session.Id) is { } localId)
            {
                Process.Start(new ProcessStartInfo(DesktopSessions.ContinueUrl(localId)) { UseShellExecute = true });
                return true;
            }
            return session.Pid is { } pid && FocusWindowOf(pid);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException
                                       or ArgumentException)
        {
            return false;
        }
    }

    private static string? FindDesktopChat(string cliSessionId)
    {
        foreach (var log in DesktopLogs)
        {
            if (DesktopSessions.ReadLogTail(log) is { } text && DesktopSessions.FindLocalSessionId(text, cliSessionId) is { } id)
                return id;
        }
        return null;
    }

    /// <summary>Walks up from the Claude process (pid) to the first ancestor with a window and focuses it.</summary>
    private static bool FocusWindowOf(int pid)
    {
        var current = pid;
        for (var depth = 0; depth < 8 && current > 4; depth++)
        {
            try
            {
                using var p = Process.GetProcessById(current);
                var hwnd = p.MainWindowHandle;
                if (hwnd != IntPtr.Zero)
                {
                    if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
                    return SetForegroundWindow(hwnd);
                }
            }
            catch (ArgumentException)
            {
                return false; // process gone
            }
            current = ParentOf(current);
        }
        return false;
    }

    /// <summary>Parent process id from a Toolhelp snapshot (no WMI, no extra package).</summary>
    private static int ParentOf(int pid)
    {
        var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snapshot == INVALID_HANDLE) return 0;
        try
        {
            var entry = new PROCESSENTRY32 { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32>() };
            for (var ok = Process32First(snapshot, ref entry); ok; ok = Process32Next(snapshot, ref entry))
                if (entry.th32ProcessID == pid) return (int)entry.th32ParentProcessID;
            return 0;
        }
        finally
        {
            CloseHandle(snapshot);
        }
    }

    private const uint TH32CS_SNAPPROCESS = 0x00000002;
    private static readonly IntPtr INVALID_HANDLE = new(-1);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32
    {
        public uint dwSize, cntUsage, th32ProcessID;
        public IntPtr th32DefaultHeapID;
        public uint th32ModuleID, cntThreads, th32ParentProcessID;
        public int pcPriClassBase;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExeFile;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32FirstW")]
    private static extern bool Process32First(IntPtr snapshot, ref PROCESSENTRY32 entry);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "Process32NextW")]
    private static extern bool Process32Next(IntPtr snapshot, ref PROCESSENTRY32 entry);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    private const int SW_RESTORE = 9;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);
}
