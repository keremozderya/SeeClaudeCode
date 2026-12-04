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

/// <summary>Where the thought bubble sits relative to the mascot plate. "Left" extends left (right edges aligned), "Right" extends right (left edges aligned).</summary>
public enum BubbleSide { AboveLeft, AboveRight, BelowLeft, BelowRight }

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

    /// <summary>
    /// Top-left of the mascot plate whose bottom-right sits on <paramref name="anchor"/> (default: work-area corner minus
    /// <paramref name="gap"/>; an off-screen anchor also falls back), clamped so the whole plate stays on <paramref name="screen"/>,
    /// plus the side where a bubble of the given size fits. The bubble never moves the plate.
    /// </summary>
    public static (double PlateLeft, double PlateTop, BubbleSide Side) PlacePlate(AnchorPoint? anchor, double plateWidth, double plateHeight,
        double bubbleWidth, double bubbleHeight, Box workArea, Box screen, double gap)
    {
        var (left, top) = Place(anchor, plateWidth, plateHeight, workArea, screen, gap);
        var right = left + plateWidth;
        var bottom = top + plateHeight;
        var leftSide = right - bubbleWidth >= screen.Left || left + bubbleWidth > screen.Right;
        var above = top - bubbleHeight >= screen.Top || bottom + bubbleHeight > screen.Bottom;
        var side = (above, leftSide) switch
        {
            (true, true) => BubbleSide.AboveLeft,
            (true, false) => BubbleSide.AboveRight,
            (false, true) => BubbleSide.BelowLeft,
            _ => BubbleSide.BelowRight,
        };
        return (left, top, side);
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
