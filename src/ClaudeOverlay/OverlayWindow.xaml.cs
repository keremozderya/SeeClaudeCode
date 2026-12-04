using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using ClaudeOverlay.Core;
using Microsoft.Win32;

namespace ClaudeOverlay;

/// <summary>Always-on-top, draggable corner window hosting the <see cref="OverlayView"/>.</summary>
public partial class OverlayWindow : Window
{
    private const double EdgeGap = 4; // plus the view's 12 px shadow margin = 16 from the screen edge
    private const double ClickSlop = 4; // px a press may move and still count as a click

    private static readonly string PositionFile = Path.Combine(AppContext.BaseDirectory, "position.json");

    private readonly SessionTracker _tracker;
    private readonly DispatcherTimer _keepOnTop = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool _dragging;
    private AnchorPoint? _anchor;
    private Preferences _prefs = new();
    private DispatcherTimer? _greeting;

    public OverlayWindow(SessionTracker tracker)
    {
        InitializeComponent();
        _tracker = tracker;
        _tracker.Changed += Refresh;
        _tracker.Alert += OnAlert;

        _anchor = OverlayPlacement.Load(PositionFile);
        View.Pressed += OnPressed;
        SizeChanged += (_, _) => Place();
        SystemEvents.DisplaySettingsChanged += (_, _) => Dispatcher.BeginInvoke(Place);
        SourceInitialized += (_, _) => MakeToolWindow();
        _keepOnTop.Tick += (_, _) => UpdateVisibility();

        Refresh();
    }

    /// <summary>Settings in effect: size, sounds and when to show.</summary>
    public Preferences Preferences
    {
        get => _prefs;
        set
        {
            _prefs = value;
            View.LayoutTransform = new ScaleTransform(value.Scale, value.Scale);
            Refresh();
        }
    }

    /// <summary>
    /// Shown and kept on top while the settings say so. Re-asserting topmost every tick puts it back
    /// over a full-screen browser or video player when it is allowed there.
    /// </summary>
    private void UpdateVisibility()
    {
        var fullscreen = SHQueryUserNotificationState(out var state) == 0 && VisibilityPolicy.IsFullscreenState(state);
        var top = _greeting is not null ? SessionStatus.Done : _tracker.Top; // a greeting counts as a notification
        if (!VisibilityPolicy.ShouldShow(top, fullscreen, _prefs))
        {
            if (IsVisible) Hide();
            return;
        }
        if (!IsVisible) Show();
        Place();
        BringToTop();
    }

    /// <summary>
    /// Plays the ~2 s hello animation with a "Hi!" bubble, so starting (e.g. at logon) is visible even
    /// when no chat is active. Activity meanwhile is shown as soon as it ends.
    /// </summary>
    public void Greet(string text)
    {
        _greeting?.Stop();
        _greeting = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; // safety net
        _greeting.Tick += (_, _) => EndGreeting();
        _greeting.Start();
        View.ShowHello(text, done: () =>
        {
            if (_greeting is null) return;
            _greeting.Stop();
            _greeting.Interval = TimeSpan.FromMilliseconds(600); // brief hold after the wave
            _greeting.Start();
        });
        UpdateVisibility();
        _keepOnTop.Start();
    }

    private void EndGreeting()
    {
        _greeting?.Stop();
        _greeting = null;
        Refresh();
    }

    private void Refresh()
    {
        var top = _tracker.Top;
        if (_greeting is not null) return; // the ~2 s hello plays out; EndGreeting shows the real state
        if (top is null)
        {
            _keepOnTop.Stop();
            View.Stop();
            Hide();
            return;
        }

        View.Update(_tracker.Sessions, top.Value, _tracker.AnyWorking);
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

    private void OnAlert(AlertKind kind)
    {
        if (kind == AlertKind.Done && _prefs.SoundOnDone) SystemSounds.Asterisk.Play();
        else if (kind == AlertKind.Asking && _prefs.SoundOnQuestion) SystemSounds.Exclamation.Play();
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

    /// <summary>
    /// Press and move to drag (the new spot is remembered); press and release in place to dismiss
    /// finished chats; double-click to put it back in the default corner.
    /// </summary>
    private void OnPressed(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount >= 2)
        {
            ResetPosition();
            return;
        }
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

    [DllImport("shell32.dll")]
    private static extern int SHQueryUserNotificationState(out int state);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int x, int y, int cx, int cy, uint flags);
}
