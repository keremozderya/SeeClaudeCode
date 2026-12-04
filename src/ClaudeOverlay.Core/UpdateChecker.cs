using System.Security.Cryptography;
using System.Text.Json;

namespace ClaudeOverlay.Core;

/// <summary>A published release that can be installed: its version and the verified download.</summary>
public sealed record ReleaseInfo(Version Version, string Tag, string AssetUrl, long Size, string Sha256);

/// <summary>Reads GitHub's "latest release" answer and decides whether and what to download.</summary>
public static class UpdateChecker
{
    public const string LatestReleaseApi = "https://api.github.com/repos/keremozderya/SeeClaudeCode/releases/latest";
    public const string AssetName = "SeeClaudeCode.exe";

    // Downloads must come from this repository's releases over HTTPS.
    private const string TrustedPrefix = "https://github.com/keremozderya/SeeClaudeCode/releases/download/";

    /// <summary>
    /// The release, or null when it is a draft or prerelease, has no exe asset, the asset is not from
    /// this repository over HTTPS, or GitHub gives no SHA-256 digest to check the download against.
    /// </summary>
    public static ReleaseInfo? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (Bool(root, "draft") || Bool(root, "prerelease")) return null;
            if (!root.TryGetProperty("tag_name", out var tagEl) || tagEl.GetString() is not { } tag) return null;
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return null;
            if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array) return null;

            foreach (var a in assets.EnumerateArray())
            {
                if (Str(a, "name") != AssetName) continue;
                var url = Str(a, "browser_download_url");
                var digest = Str(a, "digest");
                if (url is null || !url.StartsWith(TrustedPrefix, StringComparison.Ordinal)) return null;
                if (digest is null || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) return null;
                var size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0;
                return new ReleaseInfo(Normalize(version), tag, url, size, digest["sha256:".Length..]);
            }
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Compares major.minor.patch only (assembly versions carry a 4th part).</summary>
    public static bool IsNewer(Version latest, Version current) => Normalize(latest) > Normalize(current);

    public static bool HashMatches(Stream content, string expectedHex) =>
        string.Equals(Convert.ToHexString(SHA256.HashData(content)), expectedHex, StringComparison.OrdinalIgnoreCase);

    private static Version Normalize(Version v) => new(v.Major, Math.Max(v.Minor, 0), Math.Max(v.Build, 0));

    private static bool Bool(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    private static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}

/// <summary>
/// Replaces the running exe with a downloaded one. Windows lets a running exe be renamed but not
/// overwritten, so the current one is moved aside (".old.exe", deleted on the next start).
/// </summary>
public static class ExeSwap
{
    public static string OldPath(string exePath) => Path.ChangeExtension(exePath, ".old.exe");

    public static void Apply(string exePath, string downloadedPath)
    {
        var old = OldPath(exePath);
        if (File.Exists(old)) File.Delete(old);
        File.Move(exePath, old);
        try
        {
            File.Move(downloadedPath, exePath);
        }
        catch
        {
            File.Move(old, exePath); // put the working version back
            throw;
        }
    }

    /// <summary>Removes the previous version left by <see cref="Apply"/>, if it is no longer running.</summary>
    public static void Cleanup(string exePath)
    {
        try { File.Delete(OldPath(exePath)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
