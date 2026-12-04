using System.Text.Json;

namespace ClaudeOverlay.Core;

public enum HookKind { UserPromptSubmit, PreToolUse, PostToolUse, PermissionRequest, Notification, Stop, SubagentStop, SessionEnd, Other }

/// <summary>One Claude Code hook invocation, as posted by the hook command's stdin JSON.</summary>
public sealed record HookEvent(string SessionId, string Cwd, HookKind Kind, string? ToolName, string? NotificationType, string? Message)
{
    // tool_input fields that best describe what a tool wants to do, in order of preference.
    private static readonly string[] DetailFields = ["command", "file_path", "url", "description"];

    /// <summary>Path of the session's transcript (.jsonl), used to look up the chat title.</summary>
    public string? TranscriptPath { get; init; }

    /// <summary>For AskUserQuestion: the question texts, in order.</summary>
    public IReadOnlyList<string>? Questions { get; init; }

    /// <summary>Claude Code process id (from the hook URL query); set by the caller, not parsed from JSON.</summary>
    public int? Pid { get; init; }

    /// <summary>Set on events from a subagent; the main agent has none.</summary>
    public string? AgentId { get; init; }

    /// <summary>First of tool_input.command / file_path / url / description.</summary>
    public string? ToolDetail { get; init; }

    /// <summary>Returns null for invalid JSON, non-objects, or a missing session_id.</summary>
    public static HookEvent? Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            var id = Str(root, "session_id");
            if (string.IsNullOrEmpty(id)) return null;
            var kind = Enum.TryParse<HookKind>(Str(root, "hook_event_name"), out var k) && k != HookKind.Other ? k : HookKind.Other;
            var input = root.TryGetProperty("tool_input", out var ti) && ti.ValueKind == JsonValueKind.Object ? ti : (JsonElement?)null;
            return new HookEvent(id, Str(root, "cwd") ?? "", kind, Str(root, "tool_name"), Str(root, "notification_type"), Str(root, "message"))
            {
                TranscriptPath = Str(root, "transcript_path"),
                AgentId = Str(root, "agent_id"),
                Questions = input is { } q ? ReadQuestions(q) : null,
                ToolDetail = input is { } d ? DetailFields.Select(f => Str(d, f)).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v)) : null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static IReadOnlyList<string>? ReadQuestions(JsonElement input)
    {
        if (!input.TryGetProperty("questions", out var qs) || qs.ValueKind != JsonValueKind.Array) return null;
        var list = qs.EnumerateArray()
            .Where(q => q.ValueKind == JsonValueKind.Object)
            .Select(q => Str(q, "question"))
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Select(s => s!)
            .ToList();
        return list.Count > 0 ? list : null;
    }

    private static string? Str(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
