namespace ClaudeOverlay.Core;

public enum SessionStatus { Working, Asking, Done }

public enum AlertKind { Asking, Done }

/// <summary>
/// One chat. It can be working, finished and waiting on questions all at once: a finished turn
/// can leave background agents running, and each agent can ask its own question.
/// </summary>
public sealed record SessionInfo(string Id, string Folder, DateTime LastUpdateUtc)
{
    /// <summary>Claude Code process id, when known.</summary>
    public int? Pid { get; init; }

    /// <summary>Path of the transcript (.jsonl), when known.</summary>
    public string? TranscriptPath { get; init; }

    /// <summary>Chat title from the transcript; the folder name when unknown.</summary>
    public string Title { get; init; } = Folder;

    /// <summary>The main agent's turn or a background agent is still running.</summary>
    public bool Working { get; init; }

    /// <summary>A turn finished and the user hasn't dismissed it yet.</summary>
    public bool Done { get; init; }

    /// <summary>Questions / approvals waiting on the user, newest first.</summary>
    public IReadOnlyList<string> Questions { get; init; } = [];

    public string? Waiting => Questions.Count > 0 ? Questions[0] : null;

    /// <summary>Most urgent: Asking &gt; Done &gt; Working.</summary>
    public SessionStatus Status =>
        Questions.Count > 0 ? SessionStatus.Asking : Done ? SessionStatus.Done : SessionStatus.Working;
}

/// <summary>
/// Tracks every Claude Code chat from hook events.
/// Not thread-safe: call from one thread (the UI dispatcher).
/// </summary>
/// <param name="titleLookup">Transcript path to chat title (null when unknown); see <see cref="TranscriptTitle.Read"/>.</param>
/// <param name="lastMessageLookup">Transcript path to the last assistant text (null when unknown); see <see cref="TranscriptTail.LastAssistantText"/>. A turn ending in a question shows as Asking, not Done.</param>
public sealed class SessionTracker(
    Func<DateTime> utcNow,
    Func<string?, string?>? titleLookup = null,
    Func<string?, string?>? lastMessageLookup = null)
{
    private static readonly HashSet<string> AskingNotificationTypes = ["permission_prompt", "elicitation_dialog"];

    // Main agent and subagents share a session_id; subagent events carry an agent_id.
    private const string MainAgent = "";

    private sealed class State(string id)
    {
        public string Id { get; } = id;
        public string Folder = "Claude";
        public string? Title;
        public int? Pid;
        public string? TranscriptPath;
        public bool MainWorking;
        public readonly HashSet<string> ActiveAgents = new();
        public bool Done;
        public DateTime DoneAtUtc;
        public readonly Dictionary<string, (string Text, long Seq)> Asking = new();
        public DateTime LastUpdateUtc;

        public bool Working => MainWorking || ActiveAgents.Count > 0;
        public bool IsEmpty => !Working && !Done && Asking.Count == 0;

        public SessionInfo ToInfo() => new(Id, Folder, LastUpdateUtc)
        {
            Title = Title ?? Folder,
            Pid = Pid,
            TranscriptPath = TranscriptPath,
            Working = Working,
            Done = Done,
            Questions = Asking.Values.OrderByDescending(a => a.Seq).Select(a => a.Text).ToList(),
        };
    }

    private readonly Dictionary<string, State> _sessions = new();
    private long _seq; // orders questions; the newest is listed first

    /// <summary>Raised after any change.</summary>
    public event Action? Changed;

    /// <summary>Raised for each new question and each newly finished turn.</summary>
    public event Action<AlertKind>? Alert;

    public IReadOnlyList<SessionInfo> Sessions =>
        _sessions.Values.Select(s => s.ToInfo()).OrderByDescending(s => s.LastUpdateUtc).ToList();

    public bool AnyWorking => _sessions.Values.Any(s => s.Working);

    /// <summary>Most urgent status over all chats: Asking &gt; Done &gt; Working; null when none.</summary>
    public SessionStatus? Top
    {
        get
        {
            if (_sessions.Values.Any(s => s.Asking.Count > 0)) return SessionStatus.Asking;
            if (_sessions.Values.Any(s => s.Done)) return SessionStatus.Done;
            if (_sessions.Count > 0) return SessionStatus.Working;
            return null;
        }
    }

    public void Apply(HookEvent e)
    {
        _sessions.TryGetValue(e.SessionId, out var state);

        if (e.Kind == HookKind.SessionEnd)
        {
            if (_sessions.Remove(e.SessionId)) Changed?.Invoke();
            return;
        }

        // idle_prompt arrives ~60 s after Claude stops waiting on anything. A main turn still
        // "working" then was interrupted (Esc sends no Stop).
        if (e.Kind == HookKind.Notification && e.NotificationType == "idle_prompt")
        {
            if (state is { MainWorking: true } && !state.Asking.ContainsKey(MainAgent))
            {
                state.MainWorking = false;
                if (state.IsEmpty) _sessions.Remove(state.Id);
                Changed?.Invoke();
            }
            return;
        }

        if (!IsRelevant(e)) return;

        var isNew = state is null;
        state ??= _sessions[e.SessionId] = new State(e.SessionId);
        state.Folder = FolderName(e.Cwd);
        state.LastUpdateUtc = utcNow();
        state.Pid = e.Pid ?? state.Pid;
        state.TranscriptPath = e.TranscriptPath ?? state.TranscriptPath;
        if (isNew || e.Kind is HookKind.UserPromptSubmit or HookKind.Stop)
            state.Title = titleLookup?.Invoke(e.TranscriptPath) ?? state.Title;

        var agent = e.AgentId ?? MainAgent;
        AlertKind? alert = null;
        switch (e.Kind)
        {
            case HookKind.UserPromptSubmit:
                state.MainWorking = true;
                state.Done = false;
                state.Asking.Remove(MainAgent);
                break;

            case HookKind.PreToolUse when e.ToolName is "AskUserQuestion" or "ExitPlanMode":
            case HookKind.PermissionRequest:
            case HookKind.Notification:
                // A permission notification usually follows a PermissionRequest; keep that richer text.
                if (e.Kind == HookKind.Notification && state.Asking.Count > 0) break;
                if (!state.Asking.ContainsKey(agent)) alert = AlertKind.Asking;
                state.Asking[agent] = (WaitingFor(e), ++_seq);
                MarkActive(state, agent);
                break;

            case HookKind.PreToolUse:
            case HookKind.PostToolUse:
                state.Asking.Remove(agent);
                MarkActive(state, agent);
                break;

            case HookKind.SubagentStop:
                state.ActiveAgents.Remove(agent);
                state.Asking.Remove(agent);
                break;

            case HookKind.Stop:
                var question = QuestionText.Extract(lastMessageLookup?.Invoke(e.TranscriptPath));
                if (question is not null)
                {
                    state.MainWorking = false;
                    if (!state.Asking.ContainsKey(MainAgent)) alert = AlertKind.Asking;
                    state.Asking[MainAgent] = (question, ++_seq);
                    break;
                }
                state.MainWorking = false;
                state.Asking.Remove(MainAgent);
                if (!state.Done) alert = AlertKind.Done;
                state.Done = true;
                state.DoneAtUtc = state.LastUpdateUtc;
                break;
        }

        if (state.IsEmpty) _sessions.Remove(state.Id);
        if (alert is { } a) Alert?.Invoke(a);
        Changed?.Invoke();
    }

    /// <summary>Dismisses every "Bitti"; chats with nothing else going on disappear.</summary>
    public void AcknowledgeDone()
    {
        var any = false;
        foreach (var s in _sessions.Values.Where(s => s.Done))
        {
            s.Done = false;
            any = true;
        }
        if (!any) return;
        RemoveEmpty();
        Changed?.Invoke();
    }

    /// <summary>Dismisses one chat's "Bitti" (e.g. after its notification was clicked to open it).</summary>
    public void AcknowledgeDone(string sessionId)
    {
        if (!_sessions.TryGetValue(sessionId, out var s) || !s.Done) return;
        s.Done = false;
        RemoveEmpty();
        Changed?.Invoke();
    }

    /// <summary>Dismisses "Bitti" that has been showing longer than <paramref name="maxAge"/>.</summary>
    public void DismissDoneOlderThan(TimeSpan maxAge)
    {
        var cutoff = utcNow() - maxAge;
        var any = false;
        foreach (var s in _sessions.Values.Where(s => s.Done && s.DoneAtUtc < cutoff))
        {
            s.Done = false;
            any = true;
        }
        if (!any) return;
        RemoveEmpty();
        Changed?.Invoke();
    }

    /// <summary>
    /// Forgets work with no events for <paramref name="workingMaxAge"/> (interrupted, no Stop) and
    /// questions older than <paramref name="askingMaxAge"/> (a question may wait while the user is away).
    /// "Bitti" stays until dismissed.
    /// </summary>
    public void PruneStale(TimeSpan workingMaxAge, TimeSpan askingMaxAge)
    {
        var now = utcNow();
        var any = false;
        foreach (var s in _sessions.Values)
        {
            if (s.Working && s.Asking.Count == 0 && s.LastUpdateUtc < now - workingMaxAge)
            {
                s.MainWorking = false;
                s.ActiveAgents.Clear();
                any = true;
            }
            if (s.Asking.Count > 0 && s.LastUpdateUtc < now - askingMaxAge)
            {
                s.Asking.Clear();
                s.MainWorking = false;
                s.ActiveAgents.Clear();
                any = true;
            }
        }
        if (!any) return;
        RemoveEmpty();
        Changed?.Invoke();
    }

    public static string FolderName(string cwd)
    {
        var trimmed = cwd.TrimEnd('\\', '/');
        var cut = trimmed.LastIndexOfAny(['\\', '/']);
        var name = cut >= 0 ? trimmed[(cut + 1)..] : trimmed;
        return name.Length == 0 ? "Claude" : name;
    }

    private static void MarkActive(State state, string agent)
    {
        if (agent == MainAgent)
        {
            // After Stop the main agent is idle; a late main-agent event must not restart it.
            if (!state.Done) state.MainWorking = true;
        }
        else
        {
            state.ActiveAgents.Add(agent);
        }
    }

    private static bool IsRelevant(HookEvent e) => e.Kind switch
    {
        HookKind.UserPromptSubmit or HookKind.PreToolUse or HookKind.PostToolUse
            or HookKind.PermissionRequest or HookKind.Stop or HookKind.SubagentStop => true,
        HookKind.Notification => IsAskingNotification(e),
        _ => false,
    };

    private static string WaitingFor(HookEvent e)
    {
        switch (e.Kind)
        {
            case HookKind.PreToolUse:
                var t = Texts.Current;
                if (e.ToolName == "ExitPlanMode") return t.PlanApproval;
                if (e.Questions is not { Count: > 0 } qs) return t.AskingFallback;
                return qs.Count > 1 ? $"{qs[0]} {string.Format(t.MoreQuestions, qs.Count - 1)}" : qs[0];
            case HookKind.PermissionRequest:
                var prefix = Texts.Current.ApprovalPrefix;
                return e.ToolDetail is { } d ? $"{prefix}: {e.ToolName} — {d}" : $"{prefix}: {e.ToolName}";
            default:
                return e.Message ?? Texts.Current.ApprovalFallback;
        }
    }

    private static bool IsAskingNotification(HookEvent e) =>
        e.NotificationType is { } type
            ? AskingNotificationTypes.Contains(type)
            : e.Message?.Contains("permission", StringComparison.OrdinalIgnoreCase) == true;

    private void RemoveEmpty()
    {
        foreach (var id in _sessions.Values.Where(s => s.IsEmpty).Select(s => s.Id).ToList())
            _sessions.Remove(id);
    }
}
