using System.Text.Json.Nodes;

namespace ClaudeOverlay.Core.Tests;

public class HooksInstallerTests
{
    private const string Existing = """
        {
          "hooks": {
            "PostToolUse": [
              { "matcher": "Bash", "hooks": [ { "type": "command", "command": "node \"$HOME/.claude/hooks/other-hook.mjs\"", "shell": "bash" } ] }
            ]
          },
          "outputStyle": "Concise"
        }
        """;

    private static JsonObject Hooks(string json) => JsonNode.Parse(json)!["hooks"]!.AsObject();

    private static int OurCount(string json) =>
        Hooks(json).Sum(kv => kv.Value!.AsArray()
            .SelectMany(g => g!["hooks"]!.AsArray())
            .Count(h => h!["command"]!.GetValue<string>() == HooksInstaller.Command));

    [Fact]
    public void Install_keeps_existing_hooks()
    {
        var post = Hooks(HooksInstaller.Install(Existing))["PostToolUse"]!.AsArray();
        Assert.Equal(2, post.Count);
        Assert.Equal("Bash", post[0]!["matcher"]!.GetValue<string>());
    }

    [Fact]
    public void Install_twice_has_no_duplicates()
    {
        var once = HooksInstaller.Install(Existing);
        var twice = HooksInstaller.Install(once);
        Assert.Equal(8, OurCount(twice));
        Assert.Equal(2, Hooks(twice)["PostToolUse"]!.AsArray().Count);
    }

    [Fact]
    public void Install_on_empty_string_creates_all_events()
    {
        var hooks = Hooks(HooksInstaller.Install("  "));
        Assert.Equal(HooksInstaller.Events.OrderBy(x => x), hooks.Select(kv => kv.Key).OrderBy(x => x));
        var hook = hooks["Stop"]![0]!["hooks"]![0]!;
        Assert.Equal("command", hook["type"]!.GetValue<string>());
        Assert.Equal("bash", hook["shell"]!.GetValue<string>());
        Assert.Equal(5, hook["timeout"]!.GetValue<int>());
        Assert.Null(hooks["Stop"]![0]!["matcher"]);
        Assert.Null(hooks["SubagentStop"]![0]!["matcher"]);
        Assert.Equal("AskUserQuestion|ExitPlanMode", hooks["PreToolUse"]![0]!["matcher"]!.GetValue<string>());
        Assert.Equal("*", hooks["PostToolUse"]![0]!["matcher"]!.GetValue<string>());
    }

    [Fact]
    public void Install_keeps_other_top_level_settings()
    {
        var root = JsonNode.Parse(HooksInstaller.Install(Existing))!;
        Assert.Equal("Concise", root["outputStyle"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("[]")]
    public void Invalid_json_throws_FormatException(string json) =>
        Assert.Throws<FormatException>(() => HooksInstaller.Install(json));

    [Fact]
    public void Uninstall_removes_only_ours()
    {
        var hooks = Hooks(HooksInstaller.Uninstall(HooksInstaller.Install(Existing)));
        Assert.Equal(["PostToolUse"], hooks.Select(kv => kv.Key));
        Assert.Single(hooks["PostToolUse"]!.AsArray());
    }

    [Fact]
    public void Uninstall_drops_empty_hooks_object()
    {
        var root = JsonNode.Parse(HooksInstaller.Uninstall(HooksInstaller.Install("{}")))!.AsObject();
        Assert.False(root.ContainsKey("hooks"));
    }

    [Fact]
    public void Command_is_silent_and_never_fails()
    {
        Assert.Contains(">/dev/null 2>&1 || true", HooksInstaller.Command);
        Assert.Contains("--max-time 1", HooksInstaller.Command);
        // Git Bash's $PPID is an MSYS number (often 1); /proc/$$/winpid is the real Windows pid of the hook shell.
        Assert.Contains("\"http://localhost:47823/event?pid=$(cat /proc/$$/winpid 2>/dev/null)\"", HooksInstaller.Command);
    }

    [Fact]
    public void InstallFile_writes_backup()
    {
        var dir = Directory.CreateTempSubdirectory("overlay-test-");
        try
        {
            var path = Path.Combine(dir.FullName, "settings.json");
            File.WriteAllText(path, Existing);

            HooksInstaller.InstallFile(path);

            var backup = Assert.Single(dir.GetFiles("settings.json.bak-overlay-*"));
            Assert.Equal(Existing, File.ReadAllText(backup.FullName));
            Assert.Equal(8, OurCount(File.ReadAllText(path)));
            Assert.False(File.ReadAllBytes(path).AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void InstallFile_creates_missing_file_without_backup()
    {
        var dir = Directory.CreateTempSubdirectory("overlay-test-");
        try
        {
            var path = Path.Combine(dir.FullName, "settings.json");
            HooksInstaller.InstallFile(path);
            Assert.Equal(8, OurCount(File.ReadAllText(path)));
            Assert.Empty(dir.GetFiles("*.bak-overlay-*"));
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void InstallFile_leaves_invalid_file_untouched()
    {
        var dir = Directory.CreateTempSubdirectory("overlay-test-");
        try
        {
            var path = Path.Combine(dir.FullName, "settings.json");
            File.WriteAllText(path, "{ broken");
            Assert.Throws<FormatException>(() => HooksInstaller.InstallFile(path));
            Assert.Equal("{ broken", File.ReadAllText(path));
        }
        finally { dir.Delete(true); }
    }

    private const string OldCommand =
        "curl -s -o /dev/null --max-time 1 -X POST -H 'Content-Type: application/json' --data-binary @- http://localhost:47823/event >/dev/null 2>&1 || true";

    [Fact]
    public void NeedsUpdate_true_for_old_command()
    {
        // Swap the command inside the parsed JSON (the serialized form escapes its quotes).
        var root = JsonNode.Parse(HooksInstaller.Install("{}"))!;
        foreach (var (_, groups) in root["hooks"]!.AsObject())
            foreach (var group in groups!.AsArray())
                foreach (var hook in group!["hooks"]!.AsArray())
                    hook!["command"] = OldCommand;
        Assert.True(HooksInstaller.NeedsUpdate(root.ToJsonString()));
    }

    [Fact]
    public void NeedsUpdate_false_for_current_install()
    {
        Assert.False(HooksInstaller.NeedsUpdate(HooksInstaller.Install(Existing)));
    }

    [Fact]
    public void NeedsUpdate_false_when_not_installed_or_invalid()
    {
        Assert.False(HooksInstaller.NeedsUpdate(""));
        Assert.False(HooksInstaller.NeedsUpdate("{}"));
        Assert.False(HooksInstaller.NeedsUpdate(Existing));
        Assert.False(HooksInstaller.NeedsUpdate("{ nope"));
    }

    [Fact]
    public void NeedsUpdate_true_when_one_event_missing()
    {
        var root = JsonNode.Parse(HooksInstaller.Install("{}"))!.AsObject();
        root["hooks"]!.AsObject().Remove("Stop");
        Assert.True(HooksInstaller.NeedsUpdate(root.ToJsonString()));
    }

    [Fact]
    public void NeedsUpdate_true_when_matcher_is_outdated()
    {
        var root = JsonNode.Parse(HooksInstaller.Install("{}"))!.AsObject();
        root["hooks"]!["PreToolUse"]![0]!["matcher"] = "AskUserQuestion";
        Assert.True(HooksInstaller.NeedsUpdate(root.ToJsonString()));
    }

    [Fact]
    public void NeedsUpdate_ignores_matchers_of_other_peoples_groups()
    {
        var root = JsonNode.Parse(HooksInstaller.Install(Existing))!.AsObject();
        root["hooks"]!["PostToolUse"]![0]!["matcher"] = "Edit";
        Assert.False(HooksInstaller.NeedsUpdate(root.ToJsonString()));
    }
}
