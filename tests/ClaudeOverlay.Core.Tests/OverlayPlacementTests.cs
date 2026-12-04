namespace ClaudeOverlay.Core.Tests;

public class OverlayPlacementTests
{
    private static readonly Box WorkArea = new(0, 0, 1920, 1032);
    private static readonly Box Screen = new(0, 0, 1920, 1080);

    [Fact]
    public void Default_is_bottom_right_of_work_area_with_gap()
    {
        var (left, top) = OverlayPlacement.Place(null, 200, 100, WorkArea, Screen, 16);
        Assert.Equal((1920 - 16 - 200, 1032 - 16 - 100), (left, top));
    }

    [Fact]
    public void Saved_anchor_keeps_bottom_right_corner_when_size_changes()
    {
        var anchor = new AnchorPoint(800, 600);
        Assert.Equal((600.0, 500.0), OverlayPlacement.Place(anchor, 200, 100, WorkArea, Screen, 16));
        Assert.Equal((500.0, 300.0), OverlayPlacement.Place(anchor, 300, 300, WorkArea, Screen, 16)); // bubble grew upward
    }

    [Fact]
    public void Window_is_kept_on_screen()
    {
        var nearTopLeft = new AnchorPoint(100, 50);
        Assert.Equal((0.0, 0.0), OverlayPlacement.Place(nearTopLeft, 200, 100, WorkArea, Screen, 16));
    }

    [Fact]
    public void Anchor_on_a_missing_monitor_falls_back_to_default()
    {
        var offScreen = new AnchorPoint(3500, 600);
        Assert.Equal(OverlayPlacement.Place(null, 200, 100, WorkArea, Screen, 16),
                     OverlayPlacement.Place(offScreen, 200, 100, WorkArea, Screen, 16));
    }

    [Fact]
    public void Second_monitor_on_the_left_is_allowed()
    {
        var both = new Box(-1920, 0, 3840, 1080);
        Assert.Equal((-1000.0, 400.0), OverlayPlacement.Place(new AnchorPoint(-800, 500), 200, 100, WorkArea, both, 16));
    }

    [Fact]
    public void Saved_anchor_round_trips_through_file()
    {
        var dir = Directory.CreateTempSubdirectory("overlay-pos-");
        try
        {
            var path = Path.Combine(dir.FullName, "position.json");
            OverlayPlacement.Save(path, new AnchorPoint(812.5, 640));
            Assert.Equal(new AnchorPoint(812.5, 640), OverlayPlacement.Load(path));
            OverlayPlacement.Save(path, null);
            Assert.Null(OverlayPlacement.Load(path));
        }
        finally { dir.Delete(true); }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{ broken")]
    [InlineData("""{"x":"a"}""")]
    public void Missing_or_bad_file_loads_as_null(string? content)
    {
        var dir = Directory.CreateTempSubdirectory("overlay-pos-");
        try
        {
            var path = Path.Combine(dir.FullName, "position.json");
            if (content is not null) File.WriteAllText(path, content);
            Assert.Null(OverlayPlacement.Load(path));
        }
        finally { dir.Delete(true); }
    }
}
