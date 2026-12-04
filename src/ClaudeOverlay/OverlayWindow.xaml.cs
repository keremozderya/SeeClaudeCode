using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using ClaudeOverlay.Core;
using Microsoft.Win32;

namespace ClaudeOverlay;

/// <summary>Always-on-top corner window: mascot plate, status badge and thought bubble.</summary>
public partial class OverlayWindow : Window
{
    private const double EdgeGap = 16;
    private const double ClickSlop = 4; // px a press may move and still count as a click

    private static readonly string PositionFile = Path.Combine(AppContext.BaseDirectory, "position.json");

    private static readonly Brush AmberBrush = new SolidColorBrush(Color.FromRgb(0xF2, 0xA9, 0x3B));
    private static readonly Brush GreenBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
    private static readonly Brush LightGreenBrush = new SolidColorBrush(Color.FromRgb(0x7C, 0xC4, 0x7F));
    private static readonly Brush BubbleTextBrush = new SolidColorBrush(Color.FromRgb(0xE8, 0xE6, 0xE3));

    private readonly SessionTracker _tracker;
    private readonly DispatcherTimer _keepOnTop = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _pulsing;
    private bool _dragging;
    private AnchorPoint? _anchor;

    public OverlayWindow(SessionTracker tracker)
    {
        InitializeComponent();
        _tracker = tracker;
        _tracker.Changed += Refresh;
        _tracker.Alert += OnAlert;

        _anchor = OverlayPlacement.Load(PositionFile);
        Plate.MouseLeftButtonDown += OnPressed;
        Bubble.MouseLeftButtonDown += OnPressed;
        SizeChanged += (_, _) => Place();
        SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        SourceInitialized += (_, _) => MakeToolWindow();
        _keepOnTop.Tick += (_, _) => UpdateVisibility();

        Refresh();
    }

    /// <summary>
    /// Shown and kept on top while there is something to show, full-screen apps included (user's choice):
    /// re-asserting topmost every tick puts it back over a full-screen browser or video player.
    /// </summary>
    private void UpdateVisibility()
    {
        if (!IsVisible) Show();
        Place();
        BringToTop();
    }

    private void Refresh()
    {
        var top = _tracker.Top;
        if (top is null)
        {
            _keepOnTop.Stop();
            Mascot.StopAnimation();
            SetPulse(false);
            Hide();
            return;
        }

        // Asking: laptop down beside it, hand up. Working (any chat, even if another finished): laptop
        // on the lap, typing. Only finished: laptop beside it, resting.
        var asking = top == SessionStatus.Asking;
        if (asking) Mascot.Show(MascotPose.Side, typing: false, handUp: true);
        else if (_tracker.AnyWorking) Mascot.Show(MascotPose.Lap, typing: true, handUp: false);
        else Mascot.Show(MascotPose.Side, typing: false, handUp: false);
        SetPulse(asking);
        ShowBadge(top.Value);
        ShowBubble();
        ToolTip = string.Join("\n", _tracker.Sessions.Select(Describe));

        UpdateVisibility();
        _keepOnTop.Start();
    }

    private static string Describe(SessionInfo s)
    {
        var parts = new List<string>();
        var t = Texts.Current;
        if (s.Questions.Count > 0) parts.Add(s.Questions.Count > 1 ? string.Format(t.StatusQuestions, s.Questions.Count) : t.StatusQuestion);
        if (s.Done) parts.Add(t.Done);
        if (s.Working) parts.Add(t.StatusWorking);
        return $"{s.Title} — {string.Join(", ", parts)}";
    }

    private static void OnAlert(AlertKind kind)
    {
        if (kind == AlertKind.Done) SystemSounds.Asterisk.Play();
        else SystemSounds.Exclamation.Play();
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

    /// <summary>Thought bubble: one block per waiting or finished chat (title + question / approval).</summary>
    private void ShowBubble()
    {
        var content = BubbleContent.Build(_tracker.Sessions);
        BubbleItems.Children.Clear();
        for (var i = 0; i < content.Items.Count; i++)
        {
            var item = content.Items[i];
            var block = new StackPanel { Margin = new Thickness(0, i == 0 ? 0 : 8, 0, 0) };
            block.Children.Add(new TextBlock
            {
                Text = (item.Asking ? "? " : "✓ ") + item.Title,
                Foreground = item.Asking ? AmberBrush : LightGreenBrush,
                FontWeight = FontWeights.SemiBold,
                FontSize = 13,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            block.Children.Add(new TextBlock
            {
                Text = item.Detail,
                Foreground = BubbleTextBrush,
                FontSize = 12.5,
                TextWrapping = TextWrapping.Wrap,
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 36, // two lines
            });
            BubbleItems.Children.Add(block);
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

    /// <summary>Bottom-right corner on the saved anchor (or the screen corner), kept on screen.</summary>
    private void Place()
    {
        if (_dragging) return;
        var wa = SystemParameters.WorkArea;
        var screen = new Box(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                             SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
        (Left, Top) = OverlayPlacement.Place(_anchor, ActualWidth, ActualHeight,
                                             new Box(wa.Left, wa.Top, wa.Width, wa.Height), screen, EdgeGap);
    }

    /// <summary>Press and move to drag (the new spot is remembered); press and release in place to dismiss finished chats.</summary>
    private void OnPressed(object sender, MouseButtonEventArgs e)
    {
        var (startLeft, startTop) = (Left, Top);
        _dragging = true;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            return; // button already released
        }
        finally
        {
            _dragging = false;
        }

        if (Math.Abs(Left - startLeft) < ClickSlop && Math.Abs(Top - startTop) < ClickSlop)
        {
            (Left, Top) = (startLeft, startTop);
            _tracker.AcknowledgeDone();
            return;
        }
        _anchor = new AnchorPoint(Left + ActualWidth, Top + ActualHeight);
        SaveAnchor();
        Place(); // keep it fully on screen
    }

    public void ResetPosition()
    {
        _anchor = null;
        SaveAnchor();
        Place();
    }

    private void SaveAnchor()
    {
        try { OverlayPlacement.Save(PositionFile, _anchor); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* position just isn't remembered */ }
    }

    private void MakeToolWindow()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE));
    }

    private void BringToTop()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
            SetWindowPos(hwnd, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private const int GWL_EXSTYLE = -20;
    private const long WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000;
    private static readonly IntPtr HWND_TOPMOST = new(-1);
    private const uint SWP_NOSIZE = 0x0001, SWP_NOMOVE = 0x0002, SWP_NOACTIVATE = 0x0010;

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hWnd, int nIndex);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hWnd, int nIndex, IntPtr dwNewLong);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
