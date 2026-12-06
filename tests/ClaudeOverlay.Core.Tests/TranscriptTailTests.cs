using System.Text;

namespace ClaudeOverlay.Core.Tests;

public class TranscriptTailTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("overlay-tail-");

    public void Dispose() => _dir.Delete(true);

    private string Write(params string[] lines)
    {
        var path = Path.Combine(_dir.FullName, "t.jsonl");
        File.WriteAllText(path, string.Join("\n", lines) + "\n", new UTF8Encoding(false));
        return path;
    }

    private static string Assistant(string text, bool sidechain = false) =>
        $$"""{"isSidechain":{{(sidechain ? "true" : "false")}},"message":{"role":"assistant","content":[{"type":"text","text":"{{text}}"}]},"type":"assistant"}""";

    private const string ToolUse =
        """{"isSidechain":false,"message":{"role":"assistant","content":[{"type":"tool_use","id":"x","name":"Bash","input":{}}]},"type":"assistant"}""";

    private const string ToolResult =
        """{"isSidechain":false,"message":{"role":"user","content":[{"type":"tool_result","tool_use_id":"x","content":"ok"}]},"type":"user"}""";

    private const string UserPrompt =
        """{"isSidechain":false,"message":{"role":"user","content":"hello"},"type":"user"}""";

    private const string UserPromptBlocks =
        """{"isSidechain":false,"message":{"role":"user","content":[{"type":"text","text":"hello"}]},"type":"user"}""";

    [Fact]
    public void Returns_last_assistant_text() =>
        Assert.Equal("second?", TranscriptTail.LastAssistantText(Write(Assistant("first"), Assistant("second?"))));

    [Fact]
    public void Tool_use_after_text_still_returns_text() =>
        Assert.Equal("Which?", TranscriptTail.LastAssistantText(Write(Assistant("Which?"), ToolUse)));

    [Fact]
    public void Sidechain_is_ignored() =>
        Assert.Equal("main", TranscriptTail.LastAssistantText(Write(Assistant("main"), Assistant("side", sidechain: true))));

    [Fact]
    public void User_prompt_after_text_returns_null()
    {
        Assert.Null(TranscriptTail.LastAssistantText(Write(Assistant("Which?"), UserPrompt)));
        Assert.Null(TranscriptTail.LastAssistantText(Write(Assistant("Which?"), UserPromptBlocks)));
    }

    [Fact]
    public void Tool_result_after_text_still_returns_text() =>
        Assert.Equal("Which?", TranscriptTail.LastAssistantText(Write(Assistant("Which?"), ToolResult)));

    [Fact]
    public void Joins_multiple_text_items()
    {
        var line = """{"message":{"role":"assistant","content":[{"type":"text","text":"a"},{"type":"tool_use","name":"x"},{"type":"text","text":"b"}]},"type":"assistant"}""";
        Assert.Equal("a\nb", TranscriptTail.LastAssistantText(Write(line)));
    }

    [Fact]
    public void Invalid_json_lines_are_skipped() =>
        Assert.Equal("ok", TranscriptTail.LastAssistantText(Write(Assistant("ok"), "{ broken")));

    [Fact]
    public void No_match_returns_null() =>
        Assert.Null(TranscriptTail.LastAssistantText(Write(UserPrompt, ToolUse)));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"C:\does\not\exist.jsonl")]
    public void Missing_path_returns_null(string? path) => Assert.Null(TranscriptTail.LastAssistantText(path));
}
