namespace ClaudeOverlay.Core.Tests;

// Texts.Current is global; keep tests that change it out of parallel runs.
[Collection(nameof(TextsTests))]
public class TextsTests : IDisposable
{
    public void Dispose() => Texts.Current = Texts.Turkish;

    [Theory]
    [InlineData("tr", "Bitti")]
    [InlineData("en", "Done")]
    [InlineData("de", "Done")]
    public void Picks_language_with_English_fallback(string lang, string done) =>
        Assert.Equal(done, Texts.For(lang).Done);

    [Fact]
    public void Hello_in_both_languages()
    {
        Assert.Equal("Selam!", Texts.Turkish.Hello);
        Assert.Equal("Hi!", Texts.English.Hello);
    }

    [Fact]
    public void Plan_approval_in_both_languages()
    {
        Assert.Equal("Plan onayı bekliyor", Texts.Turkish.PlanApproval);
        Assert.Equal("Plan waiting for approval", Texts.English.PlanApproval);
    }

    [Fact]
    public void Tracker_and_bubble_use_current_language()
    {
        Texts.Current = Texts.English;
        var t = new SessionTracker(() => DateTime.UtcNow);
        t.Apply(new HookEvent("a", "C:/x/p", HookKind.PermissionRequest, "Bash", null, null) { ToolDetail = "git push" });
        t.Apply(new HookEvent("b", "C:/x/q", HookKind.PreToolUse, "AskUserQuestion", null, null) { Questions = ["One?", "Two?"] });
        t.Apply(new HookEvent("c", "C:/x/r", HookKind.Stop, null, null, null));

        var details = BubbleContent.Build(t.Sessions).Items.Select(i => i.Detail).ToList();
        Assert.Contains("Approve: Bash — git push", details);
        Assert.Contains("One? (+1 more)", details);
        Assert.Contains("Done", details);
    }
}
