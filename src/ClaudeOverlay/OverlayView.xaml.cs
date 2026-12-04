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

    /// <summary>One block per question and per finished chat (title + question / approval).</summary>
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
        Bubble.Visibility = Visibility.Visible;
    }

    private static StackPanel Block(string title, Brush titleBrush, string detail, bool first)
    {
        var block = new StackPanel { Margin = new Thickness(0, first ? 0 : 8, 0, 0) };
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
            BubbleItems.Children.Add(Block((item.Asking ? "? " : "✓ ") + item.Title,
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
        Bubble.Visibility = content.Items.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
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
