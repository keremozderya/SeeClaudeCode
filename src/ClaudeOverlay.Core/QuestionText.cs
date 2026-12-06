using System.Text.RegularExpressions;

namespace ClaudeOverlay.Core;

/// <summary>Finds the question Claude ended a turn with, in plain assistant text.</summary>
public static partial class QuestionText
{
    private const int MaxLineLength = 160;
    private static readonly char[] ClosingChars = ['*', '_', '`', ')', '"', '\'', '»', '”'];
    private static readonly string[] SentenceEnds = [". ", "! ", "? "];

    [GeneratedRegex(@"^\s*(?:[#>\-*]+\s*)*(?:\d+[.)]\s+)?")]
    private static partial Regex LeadingMarkdown();

    /// <summary>
    /// The last line (or, for a long line, the last sentence) when <paramref name="message"/> ends with
    /// "?" or "？" (ignoring trailing whitespace and markdown / closing characters); otherwise null.
    /// </summary>
    public static string? Extract(string? message)
    {
        if (string.IsNullOrWhiteSpace(message)) return null;
        var end = message.TrimEnd().TrimEnd(ClosingChars).TrimEnd();
        if (!end.EndsWith('?') && !end.EndsWith('？')) return null;

        var line = message.Split('\n').Select(l => l.Trim()).Last(l => l.Length > 0);
        line = LeadingMarkdown().Replace(line, "").Trim('*', '_', '`', ' ');
        if (line.Length > MaxLineLength) line = LastSentence(line);
        return line.Length > 0 ? line : null;
    }

    private static string LastSentence(string line)
    {
        var q = line.LastIndexOfAny(['?', '？']);
        var head = q > 0 ? line[..q] : line;
        var cut = SentenceEnds.Max(s => head.LastIndexOf(s, StringComparison.Ordinal));
        return cut >= 0 ? line[(cut + 2)..].TrimStart() : line;
    }
}
