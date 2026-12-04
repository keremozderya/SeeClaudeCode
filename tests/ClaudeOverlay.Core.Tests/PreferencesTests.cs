namespace ClaudeOverlay.Core.Tests;

public class PreferencesTests : IDisposable
{
    private readonly DirectoryInfo _dir = Directory.CreateTempSubdirectory("overlay-prefs-");
    private string PathOf(string name = "preferences.json") => Path.Combine(_dir.FullName, name);

    public void Dispose() => _dir.Delete(true);

    [Fact]
    public void Defaults()
    {
        var p = new Preferences();
        Assert.Equal(FullscreenMode.OnlyAlerts, p.Fullscreen);
        Assert.True(p.ShowWhileWorking);
        Assert.Equal(DoneDismiss.OnClick, p.DoneDismiss);
        Assert.True(p.SoundOnQuestion);
        Assert.True(p.SoundOnDone);
        Assert.Equal(OverlaySize.Normal, p.Size);
        Assert.Equal(LanguagePref.Auto, p.Language);
        Assert.True(p.AutoUpdate);
    }

    [Fact]
    public void Round_trips_through_file()
    {
        var p = new Preferences
        {
            Fullscreen = FullscreenMode.Hide, ShowWhileWorking = false, DoneDismiss = DoneDismiss.After5Minutes,
            SoundOnQuestion = false, SoundOnDone = true, Size = OverlaySize.Large, Language = LanguagePref.Turkish, AutoUpdate = false,
        };
        p.Save(PathOf());
        Assert.Equal(p, Preferences.Load(PathOf()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("[]")]
    public void Missing_or_bad_file_gives_defaults(string? content)
    {
        if (content is not null) File.WriteAllText(PathOf(), content);
        Assert.Equal(new Preferences(), Preferences.Load(PathOf()));
    }

    [Fact]
    public void Unknown_or_wrong_typed_values_fall_back_per_field()
    {
        File.WriteAllText(PathOf(), """{"Fullscreen":"Sometimes","Size":"Large","SoundOnDone":"yes","ShowWhileWorking":false}""");
        var p = Preferences.Load(PathOf());
        Assert.Equal(FullscreenMode.OnlyAlerts, p.Fullscreen);
        Assert.Equal(OverlaySize.Large, p.Size);
        Assert.True(p.SoundOnDone);
        Assert.False(p.ShowWhileWorking);
    }

    [Theory]
    [InlineData(OverlaySize.Small, 0.75)]
    [InlineData(OverlaySize.Normal, 1.0)]
    [InlineData(OverlaySize.Large, 1.5)]
    public void Size_scale(OverlaySize size, double scale) => Assert.Equal(scale, new Preferences { Size = size }.Scale);

    [Theory]
    [InlineData(LanguagePref.Turkish, "en", "Bitti")]
    [InlineData(LanguagePref.English, "tr", "Done")]
    [InlineData(LanguagePref.Auto, "tr", "Bitti")]
    [InlineData(LanguagePref.Auto, "en", "Done")]
    public void Language_choice(LanguagePref pref, string windowsLanguage, string done) =>
        Assert.Equal(done, new Preferences { Language = pref }.TextsFor(windowsLanguage).Done);
}

public class VisibilityPolicyTests
{
    private static bool Show(SessionStatus? top, bool fullscreen, FullscreenMode mode = FullscreenMode.OnlyAlerts, bool whileWorking = true) =>
        VisibilityPolicy.ShouldShow(top, fullscreen, new Preferences { Fullscreen = mode, ShowWhileWorking = whileWorking });

    [Fact]
    public void Nothing_to_show_is_hidden() => Assert.False(Show(null, false, FullscreenMode.Always));

    [Theory]
    [InlineData(SessionStatus.Working, true)]
    [InlineData(SessionStatus.Asking, true)]
    [InlineData(SessionStatus.Done, true)]
    public void Normal_desktop_shows_everything(SessionStatus top, bool shown) => Assert.Equal(shown, Show(top, false));

    [Theory]
    [InlineData(FullscreenMode.Always, SessionStatus.Working, true)]
    [InlineData(FullscreenMode.OnlyAlerts, SessionStatus.Working, false)]
    [InlineData(FullscreenMode.OnlyAlerts, SessionStatus.Asking, true)]
    [InlineData(FullscreenMode.OnlyAlerts, SessionStatus.Done, true)]
    [InlineData(FullscreenMode.Hide, SessionStatus.Asking, false)]
    public void Full_screen_follows_the_setting(FullscreenMode mode, SessionStatus top, bool shown) =>
        Assert.Equal(shown, Show(top, true, mode));

    [Theory]
    [InlineData(SessionStatus.Working, false)]
    [InlineData(SessionStatus.Asking, true)]
    [InlineData(SessionStatus.Done, true)]
    public void Quiet_mode_hides_plain_work(SessionStatus top, bool shown) =>
        Assert.Equal(shown, Show(top, false, whileWorking: false));

    [Theory]
    [InlineData(1, false)] // QUNS_NOT_PRESENT
    [InlineData(2, true)]  // QUNS_BUSY (full-screen app)
    [InlineData(3, true)]  // QUNS_RUNNING_D3D_FULL_SCREEN
    [InlineData(4, true)]  // QUNS_PRESENTATION_MODE
    [InlineData(5, false)] // QUNS_ACCEPTS_NOTIFICATIONS
    public void Notification_state_means_full_screen(int state, bool fullscreen) =>
        Assert.Equal(fullscreen, VisibilityPolicy.IsFullscreenState(state));
}
