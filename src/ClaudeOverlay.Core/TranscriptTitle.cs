using System.Text;
using System.Text.Json;

namespace ClaudeOverlay.Core;

/// <summary>Reads a chat's sidebar title from its Claude Code transcript (.jsonl).</summary>
public static class TranscriptTitle
{
    private const string Marker = "\"type\":\"custom-title\"";
    private const int TailBytes = 512 * 1024;

    /// <summary>The last "custom-title" entry's customTitle, or null when there is none or the file can't be read.</summary>
    public static string? Read(string? transcriptPath)
    {
        if (string.IsNullOrEmpty(transcriptPath)) return null;
        try
        {
            using var stream = new FileStream(transcriptPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

            // Titles are rewritten often, so the tail almost always has one.
            var start = Math.Max(0, stream.Length - TailBytes);
            stream.Seek(start, SeekOrigin.Begin);
            var tail = new StreamReader(stream, Encoding.UTF8).ReadToEnd();
            var lines = tail.Split('\n');
            for (var i = lines.Length - 1; i >= 0; i--)
                if (TitleOf(lines[i]) is { } title) return title;
            if (start == 0) return null;

            // Fall back to a full forward scan, keeping the last title seen.
            stream.Seek(0, SeekOrigin.Begin);
            using var reader = new StreamReader(stream, Encoding.UTF8);
            string? last = null;
            while (reader.ReadLine() is { } line)
                if (TitleOf(line) is { } title) last = title;
            return last;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string? TitleOf(string line)
    {
        if (!line.Contains(Marker, StringComparison.Ordinal)) return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.TryGetProperty("customTitle", out var t) && t.ValueKind == JsonValueKind.String
                && !string.IsNullOrWhiteSpace(t.GetString())
                ? t.GetString()
                : null;
        }
        catch (JsonException) { return null; }
    }
}
