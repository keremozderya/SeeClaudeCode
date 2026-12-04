using System.Text.RegularExpressions;

namespace ClaudeOverlay.Core;

/// <summary>Maps a Claude Code CLI session to the Claude desktop app's own chat, via the desktop app's log.</summary>
public static partial class DesktopSessions
{
    [GeneratedRegex(@"^local_[A-Za-z0-9-]{1,64}$")]
    private static partial Regex ValidId();

    [GeneratedRegex(@"Mapping internal session (\S+) to CLI session (\S+)")]
    private static partial Regex Mapping();

    /// <summary>
    /// The desktop "local_…" id from the LAST log line mapping to <paramref name="cliSessionId"/>
    /// (case-insensitive), or null when there is none.
    /// </summary>
    public static string? FindLocalSessionId(string logText, string cliSessionId)
    {
        string? found = null;
        foreach (Match m in Mapping().Matches(logText))
        {
            if (string.Equals(m.Groups[2].Value, cliSessionId, StringComparison.OrdinalIgnoreCase) && ValidId().IsMatch(m.Groups[1].Value))
                found = m.Groups[1].Value;
        }
        return found;
    }

    /// <summary>Deep link that opens the chat in the desktop app. Throws <see cref="ArgumentException"/> for an invalid id.</summary>
    public static string ContinueUrl(string localSessionId)
    {
        if (!ValidId().IsMatch(localSessionId)) throw new ArgumentException("Not a local session id.", nameof(localSessionId));
        return $"claude://code/continue?session={localSessionId}";
    }

    /// <summary>The last <paramref name="maxBytes"/> of the log; null when missing or unreadable.</summary>
    public static string? ReadLogTail(string path, int maxBytes = 4 * 1024 * 1024)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (fs.Length > maxBytes) fs.Seek(-maxBytes, SeekOrigin.End);
            using var reader = new StreamReader(fs, System.Text.Encoding.UTF8);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }
}
