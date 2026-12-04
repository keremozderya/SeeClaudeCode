namespace ClaudeOverlay.Core.Tests;

public class DesktopSessionsTests
{
    private const string Cli = "3c43b574-1081-45b9-8f44-fbd1def40ea7";

    [Fact]
    public void Finds_local_id_from_last_matching_line()
    {
        var log = $"""
            2026-12-04 10:00:00 [info] other line
            2026-12-04 10:52:37 [info] Mapping internal session local_aaaa-1 to CLI session {Cli}
            2026-12-04 10:53:00 [info] Mapping internal session local_zzzz-9 to CLI session 11111111-1111-1111-1111-111111111111
            2026-12-04 10:54:00 [info] Mapping internal session local_bbbb-2 to CLI session {Cli.ToUpperInvariant()}
            """;
        Assert.Equal("local_bbbb-2", DesktopSessions.FindLocalSessionId(log, Cli));
    }

    [Fact]
    public void Returns_null_when_no_match()
    {
        Assert.Null(DesktopSessions.FindLocalSessionId("nothing here", Cli));
        Assert.Null(DesktopSessions.FindLocalSessionId($"Mapping internal session local_a to CLI session 9999", Cli));
    }

    [Fact]
    public void Rejects_ids_that_do_not_match_the_pattern()
    {
        Assert.Null(DesktopSessions.FindLocalSessionId($"Mapping internal session local_a/../b to CLI session {Cli}", Cli));
        Assert.Null(DesktopSessions.FindLocalSessionId($"Mapping internal session notlocal_a to CLI session {Cli}", Cli));
    }

    [Fact]
    public void ContinueUrl_formats_and_validates()
    {
        Assert.Equal("claude://code/continue?session=local_0d8d-4659", DesktopSessions.ContinueUrl("local_0d8d-4659"));
        Assert.Throws<ArgumentException>(() => DesktopSessions.ContinueUrl("local_a&b"));
        Assert.Throws<ArgumentException>(() => DesktopSessions.ContinueUrl("abc"));
    }

    [Fact]
    public void ReadLogTail_reads_only_the_tail_and_handles_missing_file()
    {
        var path = Path.Combine(Path.GetTempPath(), "overlay-log-" + Guid.NewGuid().ToString("N") + ".log");
        try
        {
            File.WriteAllText(path, "0123456789");
            Assert.Equal("0123456789", DesktopSessions.ReadLogTail(path));
            Assert.Equal("56789", DesktopSessions.ReadLogTail(path, 5));
            Assert.Null(DesktopSessions.ReadLogTail(path + ".missing"));
        }
        finally { File.Delete(path); }
    }
}
