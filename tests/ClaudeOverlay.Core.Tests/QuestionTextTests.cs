namespace ClaudeOverlay.Core.Tests;

public class QuestionTextTests
{
    [Theory]
    [InlineData("Devam edelim mi?", "Devam edelim mi?")]
    [InlineData("Ilk paragraf.\n\nIkinci paragraf.\n\nWhich one do you want?", "Which one do you want?")]
    [InlineData("Intro\n## **Which option?**", "Which option?")]
    [InlineData("Intro\n> - 1. Should I proceed?", "Should I proceed?")]
    [InlineData("Intro\n3) `Run it?`", "Run it?")]
    [InlineData("Hangisini istersin?", "Hangisini istersin?")]
    [InlineData("Hangisini istersin？", "Hangisini istersin？")]
    [InlineData("Shall we go (yes or no?)", "Shall we go (yes or no?)")]
    [InlineData("Shall we go?**", "Shall we go?")]
    [InlineData("Ready?  \n\n", "Ready?")]
    [InlineData("Say \"ok?\"", "Say \"ok?\"")]
    public void Extracts_question(string message, string expected) =>
        Assert.Equal(expected, QuestionText.Extract(message));

    [Theory]
    [InlineData("Bitti.")]
    [InlineData("Is it done? Yes it is.")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Not_a_question_returns_null(string? message) => Assert.Null(QuestionText.Extract(message));

    [Fact]
    public void Long_line_keeps_last_sentence()
    {
        var message = new string('a', 100) + ". " + new string('b', 100) + "! Do you want this?";
        Assert.Equal("Do you want this?", QuestionText.Extract(message));
    }

    [Fact]
    public void Short_line_keeps_all_sentences() =>
        Assert.Equal("Done. Ok?", QuestionText.Extract("Done. Ok?"));
}
