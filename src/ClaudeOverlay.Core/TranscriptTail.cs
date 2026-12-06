using System.Text;
using System.Text.Json;

namespace ClaudeOverlay.Core;

/// <summary>Reads what Claude last said from the end of a Claude Code transcript (.jsonl).</summary>
public static class TranscriptTail
{
    /// <summary>
    /// Text of the last main-chain assistant message in the last <paramref name="maxBytes"/> of the
    /// transcript. Null when there is none, the file can't be read, or a real user prompt came after it
    /// (the question was answered). Tool calls and tool results in between are ignored.
    /// </summary>
    public static string? LastAssistantText(string? transcriptPath, int maxBytes = 512 * 1024)
    {
        if (string.IsNullOrEmpty(transcriptPath)) return null;
        try
        {
            using var stream = new FileStream(transcriptPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(Math.Max(0, stream.Length - maxBytes), SeekOrigin.Begin);
            var lines = new StreamReader(stream, Encoding.UTF8).ReadToEnd().Split('\n');
            var answered = false;
            for (var i = lines.Length - 1; i >= 0; i--)
            {
                if (Inspect(lines[i], out var isUserPrompt) is { } text) return answered ? null : text;
                answered |= isUserPrompt;
            }
            return null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    private static string? Inspect(string line, out bool isUserPrompt)
    {
        isUserPrompt = false;
        if (string.IsNullOrWhiteSpace(line)) return null;
        try
        {
            using var doc = JsonDocument.Parse(line);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (root.TryGetProperty("isSidechain", out var side) && side.ValueKind == JsonValueKind.True) return null;
            if (!root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String) return null;
            if (!root.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object) return null;
            if (!message.TryGetProperty("content", out var content)) return null;

            var kind = type.GetString();
            if (kind == "user")
            {
                isUserPrompt = content.ValueKind == JsonValueKind.String || TextItems(content).Any();
                return null;
            }
            if (kind != "assistant") return null;
            var texts = TextItems(content).ToList();
            return texts.Count > 0 ? string.Join("\n", texts) : null;
        }
        catch (JsonException) { return null; }
    }

    private static IEnumerable<string> TextItems(JsonElement content)
    {
        if (content.ValueKind != JsonValueKind.Array) yield break;
        foreach (var item in content.EnumerateArray())
            if (item.ValueKind == JsonValueKind.Object
                && item.TryGetProperty("type", out var t) && t.GetString() == "text"
                && item.TryGetProperty("text", out var text) && text.ValueKind == JsonValueKind.String)
                yield return text.GetString()!;
    }
}
