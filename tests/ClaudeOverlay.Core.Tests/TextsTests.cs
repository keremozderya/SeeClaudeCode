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
    public void Startup_greeting_and_update_note_in_both_languages()
    {
        Assert.Equal("SeeClaudeCode hazır", Texts.Turkish.ReadyTitle);
        Assert.Equal("SeeClaudeCode is running", Texts.English.ReadyTitle);
        Assert.Equal("v1.2.3 sürümüne güncellendi", string.Format(Texts.Turkish.UpdatedTo, "v1.2.3"));
        Assert.Equal("Updated to v1.2.3", string.Format(Texts.English.UpdatedTo, "v1.2.3"));
        Assert.False(string.IsNullOrWhiteSpace(Texts.Turkish.ReadyDetail));
        Assert.False(string.IsNullOrWhiteSpace(Texts.English.ReadyDetail));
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
