namespace ClaudeOverlay.Core.Tests;

public class HookEventTests
{
    [Fact]
    public void Parses_PreToolUse()
    {
        var e = HookEvent.Parse("""{"session_id":"s1","cwd":"C:\\Users\\me\\Desktop","hook_event_name":"PreToolUse","tool_name":"AskUserQuestion"}""");
        Assert.Equal(new HookEvent("s1", @"C:\Users\me\Desktop", HookKind.PreToolUse, "AskUserQuestion", null, null), e);
    }

    [Fact]
    public void Parses_Notification_type_and_message()
    {
        var e = HookEvent.Parse("""{"session_id":"s2","cwd":"/x","hook_event_name":"Notification","notification_type":"permission_prompt","message":"Claude needs your permission"}""");
        Assert.NotNull(e);
        Assert.Equal(HookKind.Notification, e.Kind);
        Assert.Equal("permission_prompt", e.NotificationType);
        Assert.Equal("Claude needs your permission", e.Message);
    }

    [Fact]
    public void Unknown_event_is_Other()
    {
        var e = HookEvent.Parse("""{"session_id":"s3","hook_event_name":"PreCompact"}""");
        Assert.NotNull(e);
        Assert.Equal(HookKind.Other, e.Kind);
        Assert.Equal("", e.Cwd);
    }

    [Fact]
    public void Parses_AskUserQuestion_questions_and_transcript_path()
    {
        var e = HookEvent.Parse("""
            {"session_id":"s","hook_event_name":"PreToolUse","tool_name":"AskUserQuestion","transcript_path":"C:/t/s.jsonl",
             "tool_input":{"questions":[{"question":"Hangisi?","header":"H","options":[]},{"question":"İkinci?"}]}}
            """);
        Assert.NotNull(e);
        Assert.Equal("C:/t/s.jsonl", e.TranscriptPath);
        Assert.Equal(["Hangisi?", "İkinci?"], e.Questions);
    }

    [Theory]
    [InlineData("""{"command":"npm run build","description":"Build"}""", "npm run build")]
    [InlineData("""{"file_path":"C:/a.txt","content":"x"}""", "C:/a.txt")]
    [InlineData("""{"url":"https://x.dev"}""", "https://x.dev")]
    [InlineData("""{"description":"Do thing"}""", "Do thing")]
    [InlineData("""{"other":1}""", null)]
    public void Parses_tool_detail(string toolInput, string? expected)
    {
        var e = HookEvent.Parse($$"""{"session_id":"s","hook_event_name":"PermissionRequest","tool_name":"Bash","tool_input":{{toolInput}}}""");
        Assert.Equal(expected, e!.ToolDetail);
    }

    [Fact]
    public void Parses_SubagentStop()
    {
        var e = HookEvent.Parse("""{"session_id":"s","hook_event_name":"SubagentStop","agent_id":"ag1"}""");
        Assert.Equal(HookKind.SubagentStop, e!.Kind);
        Assert.Equal("ag1", e.AgentId);
    }

    [Fact]
    public void Parses_agent_id()
    {
        var e = HookEvent.Parse("""{"session_id":"s","hook_event_name":"PreToolUse","agent_id":"ag1"}""");
        Assert.Equal("ag1", e!.AgentId);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("")]
    public void Invalid_returns_null(string body) => Assert.Null(HookEvent.Parse(body));
}
