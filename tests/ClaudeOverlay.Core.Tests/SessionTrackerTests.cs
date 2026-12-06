namespace ClaudeOverlay.Core.Tests;

public class SessionTrackerTests
{
    private DateTime _now = new(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);
    private readonly SessionTracker _t;
    private readonly List<AlertKind> _alerts = new();

    public SessionTrackerTests()
    {
        _t = new SessionTracker(() => _now);
        _t.Alert += _alerts.Add;
    }

    private static HookEvent Ev(string id, HookKind kind, string? tool = null, string? ntype = null, string? msg = null) =>
        new(id, @"C:\proj\" + id, kind, tool, ntype, msg);

    [Fact]
    public void Prompt_makes_working()
    {
        _t.Apply(Ev("a", HookKind.UserPromptSubmit));
        Assert.Equal(SessionStatus.Working, _t.Top);
        Assert.Equal("a", _t.Sessions.Single().Folder);
        Assert.Empty(_alerts);
    }

    [Fact]
    public void AskUserQuestion_makes_asking_and_alerts_once()
    {
        _t.Apply(Ev("a", HookKind.PreToolUse, tool: "AskUserQuestion"));
        _t.Apply(Ev("a", HookKind.PreToolUse, tool: "AskUserQuestion"));
        Assert.Equal(SessionStatus.Asking, _t.Top);
        Assert.Single(_alerts);
        Assert.Equal(AlertKind.Asking, _alerts[0]);
    }

    [Fact]
    public void PostToolUse_after_asking_returns_to_working()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest));
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Bash"));
        Assert.Equal(SessionStatus.Working, _t.Top);
    }

    [Fact]
    public void Other_tool_PreToolUse_is_working()
    {
        _t.Apply(Ev("a", HookKind.PreToolUse, tool: "Bash"));
        Assert.Equal(SessionStatus.Working, _t.Top);
    }

    [Fact]
    public void Permission_notification_types_are_asking()
    {
        _t.Apply(Ev("a", HookKind.Notification, ntype: "permission_prompt"));
        _t.Apply(Ev("b", HookKind.Notification, ntype: "elicitation_dialog"));
        Assert.All(_t.Sessions, s => Assert.Equal(SessionStatus.Asking, s.Status));
    }

    [Fact]
    public void Idle_prompt_notification_does_not_change_done()
    {
        _t.Apply(Ev("a", HookKind.Stop));
        _t.Apply(Ev("a", HookKind.Notification, ntype: "idle_prompt", msg: "Claude is waiting for your input"));
        Assert.Equal(SessionStatus.Done, _t.Top);
    }

    [Fact]
    public void Permission_message_without_type_is_asking()
    {
        _t.Apply(Ev("a", HookKind.Notification, msg: "Claude needs your PERMISSION to use Bash"));
        Assert.Equal(SessionStatus.Asking, _t.Top);
    }

    [Fact]
    public void Stop_makes_done_and_alerts()
    {
        _t.Apply(Ev("a", HookKind.UserPromptSubmit));
        _t.Apply(Ev("a", HookKind.Stop));
        Assert.Equal(SessionStatus.Done, _t.Top);
        Assert.Equal(AlertKind.Done, Assert.Single(_alerts));
    }

    [Fact]
    public void Priority_asking_over_done_over_working()
    {
        _t.Apply(Ev("w", HookKind.UserPromptSubmit));
        _t.Apply(Ev("d", HookKind.Stop));
        _t.Apply(Ev("q", HookKind.PermissionRequest));
        Assert.Equal(SessionStatus.Asking, _t.Top);
        _t.Apply(Ev("q", HookKind.SessionEnd));
        Assert.Equal(SessionStatus.Done, _t.Top);
        _t.AcknowledgeDone();
        Assert.Equal(SessionStatus.Working, _t.Top);
    }

    [Fact]
    public void Acknowledge_one_chat_leaves_the_others()
    {
        _t.Apply(Ev("a", HookKind.Stop));
        _t.Apply(Ev("b", HookKind.Stop));
        _t.Apply(Ev("c", HookKind.PostToolUse, tool: "Read") with { AgentId = "bg" });
        _t.Apply(Ev("c", HookKind.Stop));
        _t.AcknowledgeDone("a");
        _t.AcknowledgeDone("c");
        _t.AcknowledgeDone("nope");
        Assert.Equal(["b", "c"], _t.Sessions.Select(s => s.Id).OrderBy(x => x));
        Assert.True(_t.Sessions.Single(s => s.Id == "b").Done);
        Assert.False(_t.Sessions.Single(s => s.Id == "c").Done); // still working, so it stays
    }

    [Fact]
    public void Acknowledge_removes_only_done()
    {
        _t.Apply(Ev("w", HookKind.UserPromptSubmit));
        _t.Apply(Ev("d", HookKind.Stop));
        _t.AcknowledgeDone();
        Assert.Equal("w", _t.Sessions.Single().Id);
    }

    [Fact]
    public void Empty_tracker_has_no_top()
    {
        Assert.Null(_t.Top);
        _t.Apply(Ev("a", HookKind.Stop));
        _t.AcknowledgeDone();
        Assert.Null(_t.Top);
    }

    [Fact]
    public void New_prompt_in_done_session_clears_done()
    {
        _t.Apply(Ev("a", HookKind.Stop));
        _t.Apply(Ev("a", HookKind.UserPromptSubmit));
        Assert.Equal(SessionStatus.Working, _t.Top);
    }

    [Fact]
    public void Other_events_are_ignored()
    {
        _t.Apply(Ev("a", HookKind.Other));
        Assert.Empty(_t.Sessions);
    }

    [Fact]
    public void PruneStale_drops_old_working_keeps_done_and_waiting_questions()
    {
        _t.Apply(Ev("w", HookKind.UserPromptSubmit));
        _t.Apply(Ev("q", HookKind.PermissionRequest));
        _t.Apply(Ev("d", HookKind.Stop));
        _now = _now.AddMinutes(31);
        _t.PruneStale(TimeSpan.FromMinutes(30), TimeSpan.FromHours(12));
        Assert.Equal(["q", "d"], _t.Sessions.Select(s => s.Id).OrderByDescending(x => x));
    }

    [Fact]
    public void PruneStale_drops_asking_after_its_own_limit()
    {
        _t.Apply(Ev("q", HookKind.PermissionRequest));
        _now = _now.AddHours(13);
        _t.PruneStale(TimeSpan.FromMinutes(30), TimeSpan.FromHours(12));
        Assert.Empty(_t.Sessions);
    }

    [Fact]
    public void Idle_prompt_removes_interrupted_working_session()
    {
        _t.Apply(Ev("a", HookKind.UserPromptSubmit));
        _t.Apply(Ev("a", HookKind.Notification, ntype: "idle_prompt"));
        Assert.Empty(_t.Sessions);
    }

    [Fact]
    public void Idle_prompt_keeps_asking()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash"));
        _t.Apply(Ev("a", HookKind.Notification, ntype: "idle_prompt"));
        Assert.Equal(SessionStatus.Asking, _t.Top);
    }

    [Fact]
    public void Subagent_tool_call_does_not_clear_another_agents_question()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { AgentId = "sub1", ToolDetail = "rm x" });
        _t.Apply(Ev("a", HookKind.PreToolUse, tool: "Read") with { AgentId = "sub2" });
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Read"));
        Assert.Equal(SessionStatus.Asking, _t.Top);
        Assert.Equal("Onay: Bash — rm x", _t.Sessions.Single().Waiting);
        Assert.Single(_alerts);
    }

    [Fact]
    public void Same_agent_tool_call_clears_its_question()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { AgentId = "sub1" });
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Bash") with { AgentId = "sub1" });
        Assert.Equal(SessionStatus.Working, _t.Top);
    }

    [Fact]
    public void Two_agents_waiting_show_latest_and_clear_one_by_one()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { AgentId = "s1", ToolDetail = "one" });
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { AgentId = "s2", ToolDetail = "two" });
        Assert.Equal("Onay: Bash — two", _t.Sessions.Single().Waiting);
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Bash") with { AgentId = "s2" });
        Assert.Equal("Onay: Bash — one", _t.Sessions.Single().Waiting);
    }

    [Fact]
    public void Stop_clears_main_question_but_keeps_background_agents_question()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { ToolDetail = "main" });
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { AgentId = "s1", ToolDetail = "sub" });
        _t.Apply(Ev("a", HookKind.Stop));
        var s = _t.Sessions.Single();
        Assert.True(s.Done);
        Assert.Equal(["Onay: Bash — sub"], s.Questions);
    }

    [Fact]
    public void Each_waiting_agent_is_its_own_notification()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { AgentId = "s1", ToolDetail = "one" });
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { AgentId = "s2", ToolDetail = "two" });
        Assert.Equal(["Onay: Bash — two", "Onay: Bash — one"], _t.Sessions.Single().Questions);
        Assert.Equal([AlertKind.Asking, AlertKind.Asking], _alerts);
    }

    [Fact]
    public void Finished_turn_with_background_agent_still_working()
    {
        _t.Apply(Ev("a", HookKind.UserPromptSubmit));
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Bash") with { AgentId = "bg" });
        _t.Apply(Ev("a", HookKind.Stop));
        var s = _t.Sessions.Single();
        Assert.True(s.Done);
        Assert.True(s.Working);
        Assert.True(_t.AnyWorking);
        Assert.Equal(SessionStatus.Done, _t.Top);
    }

    [Fact]
    public void Background_agent_activity_after_stop_keeps_done()
    {
        _t.Apply(Ev("a", HookKind.Stop));
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Read") with { AgentId = "bg" });
        var s = _t.Sessions.Single();
        Assert.True(s.Done);
        Assert.True(s.Working);
    }

    [Fact]
    public void SubagentStop_ends_that_agents_work()
    {
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Read") with { AgentId = "bg" });
        _t.Apply(Ev("a", HookKind.Stop));
        _t.Apply(Ev("a", HookKind.SubagentStop) with { AgentId = "bg" });
        var s = _t.Sessions.Single();
        Assert.True(s.Done);
        Assert.False(s.Working);
        Assert.False(_t.AnyWorking);
    }

    [Fact]
    public void Done_in_one_chat_does_not_stop_work_in_another()
    {
        _t.Apply(Ev("w", HookKind.UserPromptSubmit));
        _t.Apply(Ev("d", HookKind.Stop));
        Assert.True(_t.AnyWorking);
        Assert.Equal(SessionStatus.Done, _t.Top);
    }

    [Fact]
    public void Acknowledge_keeps_a_chat_that_is_still_working()
    {
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Read") with { AgentId = "bg" });
        _t.Apply(Ev("a", HookKind.Stop));
        _t.AcknowledgeDone();
        var s = _t.Sessions.Single();
        Assert.False(s.Done);
        Assert.True(s.Working);
    }

    [Fact]
    public void Changed_fires_on_apply()
    {
        var n = 0;
        _t.Changed += () => n++;
        _t.Apply(Ev("a", HookKind.UserPromptSubmit));
        Assert.Equal(1, n);
    }

    [Fact]
    public void Sessions_ordered_most_recent_first()
    {
        _t.Apply(Ev("a", HookKind.UserPromptSubmit));
        _now = _now.AddSeconds(1);
        _t.Apply(Ev("b", HookKind.UserPromptSubmit));
        Assert.Equal(new[] { "b", "a" }, _t.Sessions.Select(s => s.Id));
    }

    [Fact]
    public void Ask_question_sets_waiting_text()
    {
        _t.Apply(Ev("a", HookKind.PreToolUse, tool: "AskUserQuestion") with { Questions = ["Hangisi?", "Ya bu?", "Ve bu?"] });
        Assert.Equal("Hangisi? (+2 soru)", _t.Sessions.Single().Waiting);
    }

    [Fact]
    public void Single_question_has_no_count()
    {
        _t.Apply(Ev("a", HookKind.PreToolUse, tool: "AskUserQuestion") with { Questions = ["Hangisi?"] });
        Assert.Equal("Hangisi?", _t.Sessions.Single().Waiting);
    }

    [Fact]
    public void Question_without_text_has_fallback()
    {
        _t.Apply(Ev("a", HookKind.PreToolUse, tool: "AskUserQuestion"));
        Assert.Equal("Soru soruyor", _t.Sessions.Single().Waiting);
    }

    [Fact]
    public void Permission_request_sets_tool_and_detail()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { ToolDetail = "npm run deploy" });
        Assert.Equal("Onay: Bash — npm run deploy", _t.Sessions.Single().Waiting);
    }

    [Fact]
    public void Permission_request_without_detail()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Write"));
        Assert.Equal("Onay: Write", _t.Sessions.Single().Waiting);
    }

    [Fact]
    public void Permission_notification_does_not_overwrite_request_detail()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash") with { ToolDetail = "rm x" });
        _t.Apply(Ev("a", HookKind.Notification, ntype: "permission_prompt", msg: "Claude needs your permission to use Bash"));
        Assert.Equal("Onay: Bash — rm x", _t.Sessions.Single().Waiting);
    }

    [Fact]
    public void Permission_notification_alone_uses_message()
    {
        _t.Apply(Ev("a", HookKind.Notification, ntype: "permission_prompt", msg: "Claude needs your permission to use Bash"));
        Assert.Equal("Claude needs your permission to use Bash", _t.Sessions.Single().Waiting);
    }

    [Fact]
    public void Leaving_asking_clears_waiting()
    {
        _t.Apply(Ev("a", HookKind.PermissionRequest, tool: "Bash"));
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Bash"));
        Assert.Null(_t.Sessions.Single().Waiting);
    }

    [Fact]
    public void Title_comes_from_transcript_lookup()
    {
        var calls = new List<string?>();
        var t = new SessionTracker(() => _now, p => { calls.Add(p); return p == "T" ? "Sohbet başlığı" : null; });
        t.Apply(Ev("a", HookKind.UserPromptSubmit) with { TranscriptPath = "T" });
        Assert.Equal("Sohbet başlığı", t.Sessions.Single().Title);
        Assert.Equal(["T"], calls);
    }

    [Fact]
    public void Title_falls_back_to_folder()
    {
        _t.Apply(Ev("proj", HookKind.UserPromptSubmit) with { TranscriptPath = "T" });
        Assert.Equal("proj", _t.Sessions.Single().Title);
    }

    [Fact]
    public void Title_is_not_reread_on_every_tool_call()
    {
        var calls = 0;
        var t = new SessionTracker(() => _now, _ => { calls++; return "X"; });
        t.Apply(Ev("a", HookKind.UserPromptSubmit) with { TranscriptPath = "T" });
        t.Apply(Ev("a", HookKind.PreToolUse, tool: "Bash") with { TranscriptPath = "T" });
        t.Apply(Ev("a", HookKind.PostToolUse, tool: "Bash") with { TranscriptPath = "T" });
        t.Apply(Ev("a", HookKind.Stop) with { TranscriptPath = "T" });
        Assert.Equal(2, calls); // prompt + stop
    }

    [Fact]
    public void Done_dismisses_itself_after_the_given_time()
    {
        _t.Apply(Ev("old", HookKind.Stop));
        _now = _now.AddMinutes(4);
        _t.Apply(Ev("new", HookKind.Stop));
        _t.Apply(Ev("w", HookKind.UserPromptSubmit));
        _now = _now.AddMinutes(2);
        _t.DismissDoneOlderThan(TimeSpan.FromMinutes(5));
        Assert.Equal(["new", "w"], _t.Sessions.Select(s => s.Id).OrderBy(x => x));
        Assert.True(_t.Sessions.Single(s => s.Id == "new").Done);
    }

    [Fact]
    public void Old_done_of_a_still_working_chat_is_dismissed_but_chat_stays()
    {
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "Read") with { AgentId = "bg" });
        _t.Apply(Ev("a", HookKind.Stop));
        _now = _now.AddMinutes(6);
        _t.DismissDoneOlderThan(TimeSpan.FromMinutes(5));
        var s = _t.Sessions.Single();
        Assert.False(s.Done);
        Assert.True(s.Working);
    }

    [Theory]
    [InlineData(@"C:\Users\me\Desktop\", "Desktop")]
    [InlineData("/home/x/proj", "proj")]
    [InlineData("", "Claude")]
    public void FolderName_cases(string cwd, string expected) => Assert.Equal(expected, SessionTracker.FolderName(cwd));

    [Fact]
    public void Remembers_latest_non_null_pid_and_transcript_path()
    {
        var t = new SessionTracker(() => DateTime.UtcNow);
        t.Apply(Ev("a", HookKind.UserPromptSubmit) with { Pid = 11, TranscriptPath = "T1" });
        t.Apply(Ev("a", HookKind.PreToolUse, tool: "Bash") with { Pid = null });
        var s = Assert.Single(t.Sessions);
        Assert.Equal(11, s.Pid);
        Assert.Equal("T1", s.TranscriptPath);
        t.Apply(Ev("a", HookKind.PostToolUse, tool: "Bash") with { Pid = 22, TranscriptPath = "T2" });
        s = Assert.Single(t.Sessions);
        Assert.Equal(22, s.Pid);
        Assert.Equal("T2", s.TranscriptPath);
    }

    [Fact]
    public void Stop_with_question_message_is_asking_not_done()
    {
        var t = new SessionTracker(() => _now, lastMessageLookup: _ => "Bilgi.\nHangisini istersin?");
        var alerts = new List<AlertKind>();
        t.Alert += alerts.Add;
        t.Apply(Ev("a", HookKind.UserPromptSubmit));
        t.Apply(Ev("a", HookKind.Stop));
        var s = t.Sessions.Single();
        Assert.Equal("Hangisini istersin?", s.Waiting);
        Assert.Equal(SessionStatus.Asking, s.Status);
        Assert.False(s.Done);
        Assert.False(s.Working);
        Assert.Equal(SessionStatus.Asking, t.Top);
        Assert.Equal([AlertKind.Asking], alerts);
    }

    [Fact]
    public void Stop_with_statement_is_done()
    {
        var t = new SessionTracker(() => _now, lastMessageLookup: _ => "Hepsi tamam.");
        t.Apply(Ev("a", HookKind.Stop));
        Assert.Equal(SessionStatus.Done, t.Top);
        Assert.True(t.Sessions.Single().Done);
    }

    [Fact]
    public void Next_prompt_clears_stop_question()
    {
        var t = new SessionTracker(() => _now, lastMessageLookup: _ => "Devam?");
        t.Apply(Ev("a", HookKind.Stop));
        t.Apply(Ev("a", HookKind.UserPromptSubmit));
        Assert.Equal(SessionStatus.Working, t.Top);
        Assert.Empty(t.Sessions.Single().Questions);
    }

    [Fact]
    public void Idle_prompt_does_not_clear_stop_question()
    {
        var t = new SessionTracker(() => _now, lastMessageLookup: _ => "Devam?");
        t.Apply(Ev("a", HookKind.Stop));
        t.Apply(Ev("a", HookKind.Notification, ntype: "idle_prompt"));
        Assert.Equal(SessionStatus.Asking, t.Top);
    }

    [Fact]
    public void Stop_looks_up_message_with_transcript_path()
    {
        string? seen = null;
        var t = new SessionTracker(() => _now, lastMessageLookup: p => { seen = p; return null; });
        t.Apply(Ev("a", HookKind.Stop) with { TranscriptPath = @"C:\t.jsonl" });
        Assert.Equal(@"C:\t.jsonl", seen);
        Assert.Equal(SessionStatus.Done, t.Top);
    }

    [Fact]
    public void ExitPlanMode_is_asking_with_plan_text_until_post_tool_use()
    {
        _t.Apply(Ev("a", HookKind.PreToolUse, tool: "ExitPlanMode"));
        Assert.Equal(SessionStatus.Asking, _t.Top);
        Assert.Equal(Texts.Current.PlanApproval, _t.Sessions.Single().Waiting);
        Assert.Equal([AlertKind.Asking], _alerts);
        _t.Apply(Ev("a", HookKind.PostToolUse, tool: "ExitPlanMode"));
        Assert.Equal(SessionStatus.Working, _t.Top);
    }
}
