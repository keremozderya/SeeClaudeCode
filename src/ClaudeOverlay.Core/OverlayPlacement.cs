using System.Text.Json;

namespace ClaudeOverlay.Core;

/// <summary>A screen rectangle in WPF device-independent pixels.</summary>
public readonly record struct Box(double Left, double Top, double Width, double Height)
{
    public double Right => Left + Width;
    public double Bottom => Top + Height;
}

/// <summary>Where the user dropped the overlay: its bottom-right corner, so the bubble grows upward and left.</summary>
public sealed record AnchorPoint(double X, double Y);

public static class OverlayPlacement
{
    /// <summary>
    /// Top-left for a window of the given size whose bottom-right sits on <paramref name="anchor"/>
    /// (default: work-area corner minus <paramref name="gap"/>), kept inside <paramref name="screen"/>.
    /// An anchor outside the screen (monitor unplugged) falls back to the default.
    /// </summary>
    public static (double Left, double Top) Place(AnchorPoint? anchor, double width, double height, Box workArea, Box screen, double gap)
    {
        if (anchor is null || anchor.X < screen.Left || anchor.X > screen.Right || anchor.Y < screen.Top || anchor.Y > screen.Bottom)
            anchor = new AnchorPoint(workArea.Right - gap, workArea.Bottom - gap);
        var left = Math.Clamp(anchor.X - width, screen.Left, Math.Max(screen.Left, screen.Right - width));
        var top = Math.Clamp(anchor.Y - height, screen.Top, Math.Max(screen.Top, screen.Bottom - height));
        return (left, top);
    }

    /// <summary>Saved anchor, or null when there is none or the file is unreadable.</summary>
    public static AnchorPoint? Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty(nameof(AnchorPoint.X), out var x) && x.ValueKind == JsonValueKind.Number
                && root.TryGetProperty(nameof(AnchorPoint.Y), out var y) && y.ValueKind == JsonValueKind.Number
                ? new AnchorPoint(x.GetDouble(), y.GetDouble())
                : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return null;
        }
    }

    /// <summary>Saves the anchor; null deletes it (back to the default corner).</summary>
    public static void Save(string path, AnchorPoint? anchor)
    {
        if (anchor is null) File.Delete(path);
        else File.WriteAllText(path, JsonSerializer.Serialize(anchor));
    }
}
