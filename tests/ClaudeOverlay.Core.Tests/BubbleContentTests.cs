namespace ClaudeOverlay.Core.Tests;

public class BubbleContentTests
{
    private static readonly DateTime T0 = new(2026, 12, 4, 12, 0, 0, DateTimeKind.Utc);

    private static SessionInfo S(string id, int ageSeconds, bool working = false, bool done = false, params string[] questions) =>
        new(id, id, T0.AddSeconds(-ageSeconds)) { Title = "Sohbet " + id, Working = working, Done = done, Questions = questions };

    [Fact]
    public void Empty_when_only_working()
    {
        var b = BubbleContent.Build([S("w", 0, working: true)]);
        Assert.Empty(b.Items);
        Assert.Equal(0, b.More);
    }

    [Fact]
    public void Questions_first_then_finished_chats_most_recent_first()
    {
        var b = BubbleContent.Build([
            S("d1", 5, done: true),
            S("q1", 9, questions: "Hangisi?"),
            S("w", 0, working: true),
            S("q2", 1, questions: "Onay: Bash — ls"),
        ]);
        Assert.Equal(["Sohbet q2", "Sohbet q1", "Sohbet d1"], b.Items.Select(i => i.Title));
        Assert.Equal(new[] { true, true, false }, b.Items.Select(i => i.Asking));
        Assert.Equal("Onay: Bash — ls", b.Items[0].Detail);
        Assert.Equal("Bitti", b.Items[2].Detail);
    }

    [Fact]
    public void Every_question_of_a_chat_is_listed_and_its_done_too()
    {
        var b = BubbleContent.Build([S("a", 0, working: true, done: true, "Onay: Bash — two", "Onay: Bash — one")]);
        Assert.Equal(["Onay: Bash — two", "Onay: Bash — one", "Bitti · arka planda sürüyor"], b.Items.Select(i => i.Detail));
    }

    [Fact]
    public void At_most_five_items_and_counts_the_rest()
    {
        var b = BubbleContent.Build(Enumerable.Range(0, 7).Select(i => S("q" + i, i, questions: "?")).ToList());
        Assert.Equal(BubbleContent.MaxItems, b.Items.Count);
        Assert.Equal(5, BubbleContent.MaxItems);
        Assert.Equal(2, b.More);
    }

    [Fact]
    public void Long_detail_is_cut()
    {
        var b = BubbleContent.Build([S("q", 0, questions: new string('a', 500))]);
        Assert.Equal(BubbleContent.MaxDetailLength, b.Items[0].Detail.Length);
        Assert.EndsWith("…", b.Items[0].Detail);
    }

    [Fact]
    public void Detail_newlines_become_spaces()
    {
        var b = BubbleContent.Build([S("q", 0, questions: "satır1\nsatır2\r\n  satır3")]);
        Assert.Equal("satır1 satır2 satır3", b.Items[0].Detail);
    }

    [Fact]
    public void Items_carry_the_session_id()
    {
        var b = BubbleContent.Build([S("q", 1, questions: "?"), S("d", 0, done: true)]);
        Assert.Equal(["q", "d"], b.Items.Select(i => i.SessionId));
    }
}
