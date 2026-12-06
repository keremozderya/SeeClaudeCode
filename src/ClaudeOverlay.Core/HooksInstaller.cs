using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace ClaudeOverlay.Core;

/// <summary>Adds / removes the overlay's hooks in a Claude Code settings.json, leaving everything else alone.</summary>
public static class HooksInstaller
{
    public const string Command =
        "curl -s -o /dev/null --max-time 1 -X POST -H 'Content-Type: application/json' --data-binary @- \"http://localhost:47823/event?pid=$(cat /proc/$$/winpid 2>/dev/null)\" >/dev/null 2>&1 || true";

    public static readonly string[] Events =
        ["UserPromptSubmit", "PreToolUse", "PostToolUse", "PermissionRequest", "Notification", "Stop", "SubagentStop", "SessionEnd"];

    // PreToolUse only matters for AskUserQuestion and ExitPlanMode (plan approval); PostToolUse (*) already marks Working.
    // Keeping PreToolUse narrow halves the per-tool-call hook cost.
    private static readonly Dictionary<string, string> Matchers = new() { ["PreToolUse"] = "AskUserQuestion|ExitPlanMode" };

    // Events whose hooks take no matcher.
    private static readonly HashSet<string> NoMatcher = ["UserPromptSubmit", "Stop", "SubagentStop", "SessionEnd"];

    private const string Marker = "localhost:47823/event";

    private static readonly JsonSerializerOptions WriteOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Returns settings JSON with the overlay hooks added once. Throws <see cref="FormatException"/> for invalid JSON.</summary>
    public static string Install(string settingsJson)
    {
        var root = ParseRoot(settingsJson);
        RemoveOurs(root);
        var hooks = root["hooks"] as JsonObject ?? new JsonObject();
        root["hooks"] = hooks;
        foreach (var ev in Events)
        {
            if (hooks[ev] is not JsonArray groups)
            {
                groups = new JsonArray();
                hooks[ev] = groups;
            }
            var group = new JsonObject();
            if (!NoMatcher.Contains(ev)) group["matcher"] = Matchers.GetValueOrDefault(ev, "*");
            group["hooks"] = new JsonArray(new JsonObject
            {
                ["type"] = "command",
                ["shell"] = "bash",
                ["command"] = Command,
                ["timeout"] = 5,
            });
            groups.Add(group);
        }
        return root.ToJsonString(WriteOptions);
    }

    /// <summary>Returns settings JSON with every overlay hook removed, plus any groups / events / "hooks" left empty.</summary>
    public static string Uninstall(string settingsJson)
    {
        var root = ParseRoot(settingsJson);
        RemoveOurs(root);
        return root.ToJsonString(WriteOptions);
    }

    /// <summary>True when some overlay hooks are installed but outdated or incomplete. False when none are installed or the JSON is invalid.</summary>
    public static bool NeedsUpdate(string settingsJson)
    {
        JsonObject root;
        try { root = ParseRoot(settingsJson); }
        catch (FormatException) { return false; }
        if (root["hooks"] is not JsonObject hooks) return false;
        var ours = Events.ToDictionary(ev => ev, ev => (hooks[ev] as JsonArray)?
            .SelectMany(g => g?["hooks"] as JsonArray ?? [])
            .Where(IsOurs).ToList() ?? []);
        if (ours.Values.All(l => l.Count == 0)) return false;
        if (Events.Any(ev => HasOutdatedMatcher(hooks[ev] as JsonArray, ev))) return true;
        return ours.Values.Any(l => l.Count == 0 || l.Any(h => h?["command"]?.GetValue<string>() != Command));
    }

    private static string? ExpectedMatcher(string ev) => NoMatcher.Contains(ev) ? null : Matchers.GetValueOrDefault(ev, "*");

    private static bool HasOutdatedMatcher(JsonArray? groups, string ev) =>
        groups?.Any(g => g?["hooks"] is JsonArray hs && hs.Any(IsOurs)
            && g["matcher"]?.GetValue<string>() != ExpectedMatcher(ev)) == true;

    public static void InstallFile(string path) => Rewrite(path, Install);

    public static void UninstallFile(string path) => Rewrite(path, Uninstall);

    private static void Rewrite(string path, Func<string, string> change)
    {
        var exists = File.Exists(path);
        var original = exists ? File.ReadAllText(path) : "";
        var updated = change(original); // throws before anything is written
        if (exists) File.Copy(path, $"{path}.bak-overlay-{DateTime.Now:yyyyMMddHHmmss}", overwrite: true);
        else Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var tmp = path + ".tmp-overlay";
        File.WriteAllText(tmp, updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tmp, path, overwrite: true);
    }

    private static JsonObject ParseRoot(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new JsonObject();
        try
        {
            if (JsonNode.Parse(json) is JsonObject obj && obj["hooks"] is null or JsonObject) return obj;
        }
        catch (JsonException ex)
        {
            throw new FormatException("settings.json is not valid JSON: " + ex.Message, ex);
        }
        throw new FormatException("settings.json must be a JSON object whose \"hooks\" is an object.");
    }

    private static void RemoveOurs(JsonObject root)
    {
        if (root["hooks"] is not JsonObject hooks) return;
        foreach (var ev in hooks.Select(kv => kv.Key).ToList())
        {
            if (hooks[ev] is not JsonArray groups) continue;
            foreach (var group in groups.ToList())
            {
                if (group?["hooks"] is not JsonArray list) continue;
                foreach (var h in list.Where(IsOurs).ToList()) list.Remove(h);
                if (list.Count == 0) groups.Remove(group);
            }
            if (groups.Count == 0) hooks.Remove(ev);
        }
        if (hooks.Count == 0) root.Remove("hooks");
    }

    private static bool IsOurs(JsonNode? hook) =>
        hook?["command"] is JsonValue v && v.TryGetValue<string>(out var cmd) && cmd.Contains(Marker);
}
