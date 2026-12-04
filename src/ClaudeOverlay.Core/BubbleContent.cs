namespace ClaudeOverlay.Core;

public sealed record BubbleItem(string SessionId, bool Asking, string Title, string Detail);

/// <summary>What the thought bubble shows: every waiting question, then every finished chat.</summary>
public sealed record BubbleContent(IReadOnlyList<BubbleItem> Items, int More)
{
    public const int MaxItems = 5;
    public const int MaxDetailLength = 120;

    public static BubbleContent Build(IReadOnlyList<SessionInfo> sessions)
    {
        var ordered = sessions.OrderByDescending(s => s.LastUpdateUtc).ToList();
        var all = ordered
            .SelectMany(s => s.Questions.Select(q => new BubbleItem(s.Id, true, s.Title, Clean(q))))
            .Concat(ordered.Where(s => s.Done)
                .Select(s => new BubbleItem(s.Id, false, s.Title, s.Working ? Texts.Current.DoneStillRunning : Texts.Current.Done)))
            .ToList();
        return new BubbleContent(all.Take(MaxItems).ToList(), Math.Max(0, all.Count - MaxItems));
    }

    private static string Clean(string text)
    {
        var flat = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return flat.Length <= MaxDetailLength ? flat : flat[..(MaxDetailLength - 1)] + "…";
    }
}
