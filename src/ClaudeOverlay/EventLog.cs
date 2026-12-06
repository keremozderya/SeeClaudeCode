using System.IO;
using ClaudeOverlay.Core;

namespace ClaudeOverlay;

/// <summary>
/// One line per hook event in %TEMP%\SeeClaudeCode-events.log, so "a question never showed up" can be
/// checked against what Claude Code actually sent. Only the kind of event is kept, never message text.
/// The file is cut back to its newer half once it passes 1 MB.
/// </summary>
public static class EventLog
{
    private const long MaxBytes = 1024 * 1024;
    private static readonly string PathOfLog = Path.Combine(Path.GetTempPath(), "SeeClaudeCode-events.log");

    public static void Write(HookEvent e)
    {
        try
        {
            var id = e.SessionId.Length > 8 ? e.SessionId[..8] : e.SessionId;
            var line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {e.Kind,-17} session={id} agent={e.AgentId ?? "-"} " +
                       $"tool={e.ToolName ?? "-"} notification={e.NotificationType ?? "-"} pid={e.Pid?.ToString() ?? "-"}{Environment.NewLine}";
            var info = new FileInfo(PathOfLog);
            if (info.Exists && info.Length > MaxBytes)
            {
                var text = File.ReadAllText(PathOfLog);
                File.WriteAllText(PathOfLog, text[(text.Length / 2)..]);
            }
            File.AppendAllText(PathOfLog, line);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Diagnostics only: never let logging break the overlay.
        }
    }
}
