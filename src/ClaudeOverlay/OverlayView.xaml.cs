using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using ClaudeOverlay.Core;

namespace ClaudeOverlay;

/// <summary>
/// What the overlay looks like: mascot plate, status badge and thought bubble.
/// The window hosts it; the preview tool renders it off screen for the README images.
/// </summary>
public partial class OverlayView : UserControl
{
    private static readonly Brush AmberBrush = Frozen(Color.FromRgb(0xF2, 0xA9, 0x3B));
    private static readonly Brush GreenBrush = Frozen(Color.FromRgb(0x4C, 0xAF, 0x50));
    private static readonly Brush LightGreenBrush = Frozen(Color.FromRgb(0x7C, 0xC4, 0x7F));
    private static readonly Brush BubbleTextBrush = Frozen(Color.FromRgb(0xE8, 0xE6, 0xE3));

    private bool _pulsing;

    public OverlayView()
    {
        InitializeComponent();
        Plate.MouseLeftButtonDown += (s, e) => Pressed?.Invoke(s, e);
        Bubble.MouseLeftButtonDown += (s, e) => Pressed?.Invoke(s, e);
    }

    /// <summary>Left button pressed on the mascot or the bubble.</summary>
    public event MouseButtonEventHandler? Pressed;

    /// <summary>The mascot, e.g. to pick an animation frame when rendering stills.</summary>
    public MascotView MascotView => Mascot;

    /// <summary>When false, the asking border is drawn fully lit instead of pulsing (for still images).</summary>
    public bool AnimatePulse { get; set; } = true;

    /// <summary>Shows the given chats. <paramref name="top"/> is the most urgent status over all of them.</summary>
    public void Update(IReadOnlyList<SessionInfo> sessions, SessionStatus top, bool anyWorking)
    {
        // Asking: laptop down beside it, hand up. Working (any chat, even if another finished): laptop
        // on the lap, typing. Only finished: laptop beside it, resting.
        var asking = top == SessionStatus.Asking;
        if (asking) Mascot.Show(MascotPose.Side, typing: false, handUp: true);
        else if (anyWorking) Mascot.Show(MascotPose.Lap, typing: true, handUp: false);
        else Mascot.Show(MascotPose.Side, typing: false, handUp: false);
        SetPulse(asking);
        ShowBadge(top);
        ShowBubble(sessions);
    }

    public void Stop()
    {
        Mascot.StopAnimation();
        SetPulse(false);
    }

    private void ShowBadge(SessionStatus status)
    {
        switch (status)
        {
            case SessionStatus.Asking:
                Badge.Background = AmberBrush;
                BadgeText.Text = "?";
                Badge.Visibility = Visibility.Visible;
                break;
            case SessionStatus.Done:
                Badge.Background = GreenBrush;
                BadgeText.Text = "✓";
                Badge.Visibility = Visibility.Visible;
                break;
            default:
                Badge.Visibility = Visibility.Collapsed;
                break;
        }
    }

    /// <summary>A one-off hello (logon, update, install): the mascot pops up and waves; <paramref name="done"/> runs after.</summary>
    public void ShowHello(string text, Action? done = null)
    {
        Mascot.PlayWave(done);
        SetPulse(false);
        Badge.Visibility = Visibility.Collapsed;
        BubbleItems.Children.Clear();
        BubbleItems.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = LightGreenBrush,
            FontWeight = FontWeights.SemiBold,
            FontSize = 14,
        });
        SetBubbleVisible(true);
    }

    /// <summary>Which side the bubble is on; see <see cref="SetBubbleSide"/>.</summary>
    public BubbleSide Side { get; private set; } = BubbleSide.AboveLeft;

    /// <summary>
    /// Puts the bubble above or below the mascot, growing left or right, without moving the mascot
    /// relative to its plate: the window then places the plate where the user left it.
    /// </summary>
    public void SetBubbleSide(BubbleSide side)
    {
        if (side == Side) return;
        Side = side;
        var above = side is BubbleSide.AboveLeft or BubbleSide.AboveRight;
        var growsLeft = side is BubbleSide.AboveLeft or BubbleSide.BelowLeft;

        Reorder(Root, above ? [Bubble, PlateColumn] : [PlateColumn, Bubble]);
        Reorder(PlateColumn, above ? [Dots, PlateGrid] : [PlateGrid, Dots]);
        Reorder(Dots, above ? [BigDot, SmallDot] : [SmallDot, BigDot]);
        BigDot.Margin = above ? new Thickness(0, 5, 78, 0) : new Thickness(0, 3, 78, 5);
        SmallDot.Margin = above ? new Thickness(0, 3, 70, 0) : new Thickness(0, 4, 70, 0);

        var align = growsLeft ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        Root.HorizontalAlignment = align;
        Bubble.HorizontalAlignment = align;
        PlateColumn.HorizontalAlignment = align;
    }

    private static void Reorder(Panel panel, UIElement[] order)
    {
        panel.Children.Clear();
        foreach (var child in order) panel.Children.Add(child);
    }

    /// <summary>The mascot plate, in this view's coordinates.</summary>
    public Rect PlateRect =>
        new(Plate.TranslatePoint(new Point(0, 0), this), new Size(Plate.ActualWidth, Plate.ActualHeight));

    /// <summary>Room the bubble and its dots need next to the plate (zero when hidden).</summary>
    public Size BubbleSize
    {
        get
        {
            if (Bubble.Visibility != Visibility.Visible) return new Size(0, 0);
            Bubble.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Dots.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return new Size(Bubble.DesiredSize.Width, Bubble.DesiredSize.Height + Dots.DesiredSize.Height);
        }
    }

    /// <summary>The chat whose bubble entry is under <paramref name="point"/> (view coordinates), if any.</summary>
    public string? SessionAt(Point point)
    {
        if (Bubble.Visibility != Visibility.Visible) return null;
        var hit = InputHitTest(point) as DependencyObject;
        for (var d = hit; d is not null && d != BubbleItems; d = VisualTreeHelper.GetParent(d))
            if (d is FrameworkElement { Tag: string id }) return id;
        return null;
    }

    private void SetBubbleVisible(bool visible)
    {
        Bubble.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        Dots.Visibility = Bubble.Visibility;
    }

    private static StackPanel Block(string sessionId, string title, Brush titleBrush, string detail, bool first)
    {
        // Transparent background so the whole block (not just its text) is clickable.
        var block = new StackPanel { Margin = new Thickness(0, first ? 0 : 8, 0, 0), Tag = sessionId, Background = Brushes.Transparent };
        block.Children.Add(new TextBlock
        {
            Text = title,
            Foreground = titleBrush,
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        block.Children.Add(new TextBlock
        {
            Text = detail,
            Foreground = BubbleTextBrush,
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxHeight = 36, // two lines
        });
        return block;
    }

    private void ShowBubble(IReadOnlyList<SessionInfo> sessions)
    {
        var content = BubbleContent.Build(sessions);
        BubbleItems.Children.Clear();
        for (var i = 0; i < content.Items.Count; i++)
        {
            var item = content.Items[i];
            BubbleItems.Children.Add(Block(item.SessionId, (item.Asking ? "? " : "✓ ") + item.Title,
                                           item.Asking ? AmberBrush : LightGreenBrush, item.Detail, first: i == 0));
        }
        if (content.More > 0)
        {
            BubbleItems.Children.Add(new TextBlock
            {
                Text = string.Format(Texts.Current.MoreChats, content.More),
                Foreground = BubbleTextBrush,
                FontSize = 12,
                FontStyle = FontStyles.Italic,
                Margin = new Thickness(0, 8, 0, 0),
            });
        }
        SetBubbleVisible(content.Items.Count > 0);
    }

    private void SetPulse(bool on)
    {
        if (!AnimatePulse)
        {
            PlateBorder.BeginAnimation(Brush.OpacityProperty, null);
            PlateBorder.Opacity = on ? 1 : 0;
            _pulsing = false;
            return;
        }
        if (on == _pulsing) return;
        _pulsing = on;
        if (on)
        {
            var pulse = new DoubleAnimation(0.15, 1, TimeSpan.FromSeconds(0.5))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
            };
            PlateBorder.BeginAnimation(Brush.OpacityProperty, pulse);
        }
        else
        {
            PlateBorder.BeginAnimation(Brush.OpacityProperty, null);
            PlateBorder.Opacity = 0;
        }
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
