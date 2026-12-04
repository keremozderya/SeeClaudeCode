using System.Text;

namespace ClaudeOverlay.Core.Tests;

public class TranscriptTitleTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("overlay-title-");

    public void Dispose() => _dir.Delete(true);

    private string Write(string content)
    {
        var path = Path.Combine(_dir.FullName, "t.jsonl");
        File.WriteAllText(path, content, new UTF8Encoding(false));
        return path;
    }

    private static string TitleLine(string title) =>
        $$"""{"type":"custom-title","customTitle":"{{title}}","sessionId":"s"}""" + "\n";

    [Fact]
    public void Returns_last_custom_title()
    {
        var path = Write(TitleLine("Eski") + """{"type":"user"}""" + "\n" + TitleLine("Claude Code sekme simgesi") + """{"type":"assistant"}""" + "\n");
        Assert.Equal("Claude Code sekme simgesi", TranscriptTitle.Read(path));
    }

    [Fact]
    public void Finds_title_before_a_long_tail()
    {
        var filler = string.Concat(Enumerable.Repeat("""{"type":"assistant","text":"xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx"}""" + "\n", 30_000));
        var path = Write(TitleLine("Erken başlık") + filler);
        Assert.Equal("Erken başlık", TranscriptTitle.Read(path));
    }

    [Fact]
    public void No_title_returns_null() => Assert.Null(TranscriptTitle.Read(Write("""{"type":"user"}""" + "\n")));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"C:\does\not\exist.jsonl")]
    public void Missing_path_returns_null(string? path) => Assert.Null(TranscriptTitle.Read(path));

    [Fact]
    public void Broken_title_line_is_skipped()
    {
        var path = Write(TitleLine("İyi") + """{"type":"custom-title","customTitle":""" + "\n");
        Assert.Equal("İyi", TranscriptTitle.Read(path));
    }
}
