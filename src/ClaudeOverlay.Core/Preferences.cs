using System.Text.Json;
using System.Text.Json.Nodes;

namespace ClaudeOverlay.Core;

public enum FullscreenMode { Always, OnlyAlerts, Hide }
public enum DoneDismiss { OnClick, After5Minutes }
public enum OverlaySize { Small, Normal, Large }
public enum LanguagePref { Auto, Turkish, English }

/// <summary>The user's settings, stored as JSON next to the program (preferences.json).</summary>
public sealed record Preferences
{
    public FullscreenMode Fullscreen { get; init; } = FullscreenMode.OnlyAlerts;
    public bool ShowWhileWorking { get; init; } = true;
    public DoneDismiss DoneDismiss { get; init; } = DoneDismiss.OnClick;
    public bool SoundOnQuestion { get; init; } = true;
    public bool SoundOnDone { get; init; } = true;
    public OverlaySize Size { get; init; } = OverlaySize.Normal;
    public LanguagePref Language { get; init; } = LanguagePref.Auto;
    public bool AutoUpdate { get; init; } = true;

    public static readonly TimeSpan AutoDismissAfter = TimeSpan.FromMinutes(5);

    public double Scale => Size switch { OverlaySize.Small => 0.75, OverlaySize.Large => 1.5, _ => 1.0 };

    /// <param name="windowsLanguage">Two-letter Windows UI language, used when <see cref="Language"/> is Auto.</param>
    public Texts TextsFor(string windowsLanguage) => Language switch
    {
        LanguagePref.Turkish => Texts.Turkish,
        LanguagePref.English => Texts.English,
        _ => Texts.For(windowsLanguage),
    };

    /// <summary>Reads the file; anything missing, unreadable or invalid falls back to its default, field by field.</summary>
    public static Preferences Load(string path)
    {
        var d = new Preferences();
        JsonObject? o;
        try
        {
            o = File.Exists(path) ? JsonNode.Parse(File.ReadAllText(path)) as JsonObject : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            o = null;
        }
        if (o is null) return d;
        return new Preferences
        {
            Fullscreen = EnumOr(o, nameof(Fullscreen), d.Fullscreen),
            ShowWhileWorking = BoolOr(o, nameof(ShowWhileWorking), d.ShowWhileWorking),
            DoneDismiss = EnumOr(o, nameof(DoneDismiss), d.DoneDismiss),
            SoundOnQuestion = BoolOr(o, nameof(SoundOnQuestion), d.SoundOnQuestion),
            SoundOnDone = BoolOr(o, nameof(SoundOnDone), d.SoundOnDone),
            Size = EnumOr(o, nameof(Size), d.Size),
            Language = EnumOr(o, nameof(Language), d.Language),
            AutoUpdate = BoolOr(o, nameof(AutoUpdate), d.AutoUpdate),
        };
    }

    public void Save(string path)
    {
        var o = new JsonObject
        {
            [nameof(Fullscreen)] = Fullscreen.ToString(),
            [nameof(ShowWhileWorking)] = ShowWhileWorking,
            [nameof(DoneDismiss)] = DoneDismiss.ToString(),
            [nameof(SoundOnQuestion)] = SoundOnQuestion,
            [nameof(SoundOnDone)] = SoundOnDone,
            [nameof(Size)] = Size.ToString(),
            [nameof(Language)] = Language.ToString(),
            [nameof(AutoUpdate)] = AutoUpdate,
        };
        File.WriteAllText(path, o.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    private static T EnumOr<T>(JsonObject o, string name, T fallback) where T : struct, Enum =>
        o[name] is JsonValue v && v.TryGetValue<string>(out var s) && Enum.TryParse<T>(s, out var e) && Enum.IsDefined(e) ? e : fallback;

    private static bool BoolOr(JsonObject o, string name, bool fallback) =>
        o[name] is JsonValue v && v.TryGetValue<bool>(out var b) ? b : fallback;
}

/// <summary>Whether the overlay should be on screen right now.</summary>
public static class VisibilityPolicy
{
    private const int QunsBusy = 2, QunsRunningD3DFullScreen = 3, QunsPresentationMode = 4;

    /// <param name="top">Most urgent status over all chats; null when there are none.</param>
    /// <param name="fullscreen">A full-screen app, game, video or presentation is in front.</param>
    public static bool ShouldShow(SessionStatus? top, bool fullscreen, Preferences prefs)
    {
        if (top is null) return false;
        var alert = top is SessionStatus.Asking or SessionStatus.Done;
        if (!alert && !prefs.ShowWhileWorking) return false;
        if (!fullscreen) return true;
        return prefs.Fullscreen switch
        {
            FullscreenMode.Always => true,
            FullscreenMode.OnlyAlerts => alert,
            _ => false,
        };
    }

    /// <param name="notificationState">Result of SHQueryUserNotificationState (QUERY_USER_NOTIFICATION_STATE).</param>
    public static bool IsFullscreenState(int notificationState) =>
        notificationState is QunsBusy or QunsRunningD3DFullScreen or QunsPresentationMode;
}
