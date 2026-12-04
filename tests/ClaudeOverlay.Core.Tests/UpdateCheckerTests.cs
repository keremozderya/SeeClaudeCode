using System.Security.Cryptography;
using System.Text;

namespace ClaudeOverlay.Core.Tests;

public class UpdateCheckerTests
{
    private const string Download = "https://github.com/keremozderya/SeeClaudeCode/releases/download/v1.2.0/SeeClaudeCode.exe";

    private static string Release(string tag = "v1.2.0", bool prerelease = false, bool draft = false,
                                  string assetName = "SeeClaudeCode.exe", string url = Download,
                                  string? digest = "sha256:abc123") =>
        $$"""
        {"tag_name":"{{tag}}","prerelease":{{(prerelease ? "true" : "false")}},"draft":{{(draft ? "true" : "false")}},
         "assets":[{"name":"notes.txt","browser_download_url":"https://github.com/x","size":1},
                   {"name":"{{assetName}}","browser_download_url":"{{url}}","size":4242{{(digest is null ? "" : $",\"digest\":\"{digest}\"")}}}]}
        """;

    [Fact]
    public void Parses_latest_release()
    {
        var r = UpdateChecker.Parse(Release());
        Assert.Equal(new ReleaseInfo(new Version(1, 2, 0), "v1.2.0", Download, 4242, "abc123"), r);
    }

    [Theory]
    [InlineData("1.2.0")]
    [InlineData("v1.2")]
    public void Tag_with_or_without_v(string tag) => Assert.Equal(new Version(1, 2, 0), UpdateChecker.Parse(Release(tag))!.Version);

    [Fact]
    public void Prerelease_and_draft_are_ignored()
    {
        Assert.Null(UpdateChecker.Parse(Release(prerelease: true)));
        Assert.Null(UpdateChecker.Parse(Release(draft: true)));
    }

    [Theory]
    [InlineData("other.exe", Download, "sha256:abc")]                                       // no exe asset
    [InlineData("SeeClaudeCode.exe", "http://github.com/keremozderya/SeeClaudeCode/releases/download/v1/SeeClaudeCode.exe", "sha256:abc")] // not https
    [InlineData("SeeClaudeCode.exe", "https://evil.example/SeeClaudeCode.exe", "sha256:abc")] // other host
    [InlineData("SeeClaudeCode.exe", "https://github.com/someone/else/releases/download/v1/SeeClaudeCode.exe", "sha256:abc")]
    [InlineData("SeeClaudeCode.exe", Download, null)]                                         // no digest to verify against
    [InlineData("SeeClaudeCode.exe", Download, "md5:abc")]
    public void Untrusted_or_unverifiable_assets_are_rejected(string name, string url, string? digest) =>
        Assert.Null(UpdateChecker.Parse(Release(assetName: name, url: url, digest: digest)));

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"tag_name":"latest","assets":[]}""")]
    public void Bad_input_is_null(string json) => Assert.Null(UpdateChecker.Parse(json));

    [Theory]
    [InlineData("1.0.0", "1.0.1", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("1.1.0", "1.0.9", false)]
    [InlineData("1.0.0.0", "1.0.0", false)] // assembly versions carry a 4th part
    public void Newer(string current, string latest, bool newer) =>
        Assert.Equal(newer, UpdateChecker.IsNewer(Version.Parse(latest), Version.Parse(current)));

    [Fact]
    public void Sha256_check()
    {
        var bytes = Encoding.UTF8.GetBytes("hello");
        var hex = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        Assert.True(UpdateChecker.HashMatches(new MemoryStream(bytes), hex));
        Assert.True(UpdateChecker.HashMatches(new MemoryStream(bytes), hex.ToUpperInvariant()));
        Assert.False(UpdateChecker.HashMatches(new MemoryStream(bytes), new string('0', 64)));
    }
}

public class ExeSwapTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("overlay-swap-");
    public void Dispose() => _dir.Delete(true);

    [Fact]
    public void Swaps_new_exe_in_and_keeps_old_aside()
    {
        var current = Path.Combine(_dir.FullName, "SeeClaudeCode.exe");
        var downloaded = Path.Combine(_dir.FullName, "SeeClaudeCode.new.exe");
        File.WriteAllText(current, "old");
        File.WriteAllText(downloaded, "new");

        ExeSwap.Apply(current, downloaded);

        Assert.Equal("new", File.ReadAllText(current));
        Assert.Equal("old", File.ReadAllText(ExeSwap.OldPath(current)));
        Assert.False(File.Exists(downloaded));
    }

    [Fact]
    public void Leftover_old_exe_is_replaced_and_cleanup_removes_it()
    {
        var current = Path.Combine(_dir.FullName, "SeeClaudeCode.exe");
        var downloaded = Path.Combine(_dir.FullName, "SeeClaudeCode.new.exe");
        File.WriteAllText(ExeSwap.OldPath(current), "older");
        File.WriteAllText(current, "old");
        File.WriteAllText(downloaded, "new");

        ExeSwap.Apply(current, downloaded);
        Assert.Equal("old", File.ReadAllText(ExeSwap.OldPath(current)));

        ExeSwap.Cleanup(current);
        Assert.False(File.Exists(ExeSwap.OldPath(current)));
    }

    [Fact]
    public void Failed_move_puts_the_old_exe_back()
    {
        var current = Path.Combine(_dir.FullName, "SeeClaudeCode.exe");
        File.WriteAllText(current, "old");
        var missing = Path.Combine(_dir.FullName, "nope.exe");

        Assert.ThrowsAny<IOException>(() => ExeSwap.Apply(current, missing));
        Assert.Equal("old", File.ReadAllText(current));
    }
}
