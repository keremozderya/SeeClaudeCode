using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace ClaudeOverlay;

public enum MascotPose
{
    /// <summary>Laptop on its lap: working.</summary>
    Lap,
    /// <summary>Laptop put down beside it, facing you: asking or finished.</summary>
    Side,
    /// <summary>Hello animation: pops up from below, waves and blinks (see <see cref="MascotView.PlayWave"/>).</summary>
    Wave,
}

/// <summary>
/// Pixel-art scene: the Claude Code mascot with its laptop.
/// Drawn on a grid of "fine" pixels of <see cref="Unit"/> DIPs; the mascot's own blocks are 2x2 fine pixels
/// (the terminal mascot's half-blocks), which leaves room for highlights, shadows and a detailed laptop.
/// </summary>
public sealed class MascotView : FrameworkElement
{
    public const double Unit = 2.5;

    // Mascot body without arms, one string per terminal row ('#' = body). Each terminal row is two blocks tall.
    private static readonly string[] Body =
    [
        "...############...",
        "...##.######.##...",
        "...############...",
        "...############...",
        "....#.#....#.#....",
    ];
    private static readonly int[] LegColumns = [4, 6, 11, 13];

    public static readonly Color Orange = Color.FromRgb(0xD9, 0x77, 0x57);
    private static readonly Brush O = B(0xD9, 0x77, 0x57);       // body
    private static readonly Brush OLight = B(0xEC, 0x95, 0x78);  // top-left light
    private static readonly Brush ODark = B(0xB5, 0x5D, 0x40);   // bottom-right shade
    private static readonly Brush Eye = B(0x1A, 0x19, 0x18);
    private static readonly Brush Glint = B(0xFF, 0xFF, 0xFF);
    private static readonly Brush Lid = B(0xC9, 0xC6, 0xC1);
    private static readonly Brush LidShade = B(0x9E, 0x9B, 0x96);
    private static readonly Brush Bezel = B(0x2E, 0x2D, 0x2B);
    private static readonly Brush Display = B(0x14, 0x13, 0x12);
    private static readonly Brush Cam = B(0x6A, 0x68, 0x64);
    private static readonly Brush Deck = B(0xB8, 0xB5, 0xB0);
    private static readonly Brush Key = B(0x7E, 0x7B, 0x77);
    private static readonly Brush Pad = B(0xD3, 0xD0, 0xCB);
    private static readonly Brush DeckEdge = B(0x6F, 0x6C, 0x68);
    private static readonly Brush Shadow = Freeze(new SolidColorBrush(Color.FromArgb(0x55, 0, 0, 0)));

    private static readonly Brush[] CodeColors =
    [
        B(0xE8, 0xE6, 0xE3), O, B(0x5D, 0xCA, 0xA5), B(0xAF, 0xA9, 0xEC), B(0x88, 0x87, 0x80),
    ];

    // Code lines on the screen: (indent, [segment length, color index]...).
    private static readonly (int Indent, (int Len, int Color)[] Segs)[] Code =
    [
        (0, [(3, 3), (5, 0), (2, 4)]),
        (2, [(4, 1), (6, 0)]),
        (2, [(2, 2), (3, 0), (4, 4)]),
        (4, [(5, 0), (3, 1)]),
        (2, [(3, 3), (2, 4)]),
        (0, [(1, 0)]),
        (0, [(4, 2), (4, 0), (3, 1)]),
        (2, [(6, 0), (2, 3)]),
        (4, [(3, 1), (5, 0)]),
        (2, [(4, 4)]),
    ];

    // Open laptop seen from the front (put down beside the mascot): 28 wide, 20 tall.
    // Screen 20x15 centred over a deck that widens towards the viewer.
    private const int LaptopWidth = 28, ScreenX = 4, ScreenW = 20, ScreenH = 15;

    private static readonly Brush LidLight = B(0xE4, 0xE1, 0xDC);
    private static readonly Brush Hinge = B(0x55, 0x53, 0x50);
    private static readonly Brush[] FaceGlow = [B(0xF2, 0xA8, 0x8E), B(0xEE, 0x9C, 0x80)]; // screen light, flickering

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(180) };
    private int _frame;
    private MascotPose _pose = MascotPose.Side;
    private bool _typing;
    private bool _handUp;
    private Action? _waveDone;

    private static readonly TimeSpan TypingFrame = TimeSpan.FromMilliseconds(180), WaveFrame = TimeSpan.FromMilliseconds(WaveFrameMs);
    // Wave timeline, one entry per frame: how far below its place the mascot is, and where the right arm is.
    private static readonly int[] WaveRise = [20, 13, 7, 3, 0, -2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
    private static readonly int[] WaveArm = [8, 8, 8, 8, 8, 4, 1, 4, 1, 4, 1, 4, 1, 4, 8, 8, 8];
    private const int WaveBlinkFrame = 11;

    /// <summary>Frames in the hello animation, each <see cref="WaveFrameMs"/> long.</summary>
    public static int WaveFrameCount => WaveRise.Length;
    public const int WaveFrameMs = 110;

    public MascotView()
    {
        RenderOptions.SetEdgeMode(this, EdgeMode.Aliased);
        SnapsToDevicePixels = true;
        ClipToBounds = true; // the hello animation rises from below the edge
        _timer.Tick += (_, _) =>
        {
            _frame++;
            if (_pose == MascotPose.Wave && _frame >= WaveRise.Length)
            {
                _timer.Stop();
                _frame = WaveRise.Length - 1;
                var done = _waveDone;
                _waveDone = null;
                done?.Invoke();
                return;
            }
            InvalidateVisual();
        };
        Resize();
    }

    /// <param name="typing">Animate arms, code and cursor (only meaningful on the lap).</param>
    /// <param name="handUp">Raise a hand, as when asking something.</param>
    public void Show(MascotPose pose, bool typing, bool handUp)
    {
        if (_pose == pose && _typing == typing && _handUp == handUp) return;
        (_pose, _typing, _handUp) = (pose, typing, handUp);
        _waveDone = null;
        _timer.Interval = TypingFrame;
        if (typing) _timer.Start();
        else
        {
            _timer.Stop();
            _frame = 0;
        }
        Resize();
        InvalidateVisual();
    }

    /// <summary>Plays the ~2 s hello animation once, then calls <paramref name="done"/>.</summary>
    public void PlayWave(Action? done)
    {
        (_pose, _typing, _handUp, _frame, _waveDone) = (MascotPose.Wave, false, false, 0, done);
        _timer.Interval = WaveFrame;
        _timer.Start();
        Resize();
        InvalidateVisual();
    }

    public void StopAnimation() => _timer.Stop();

    /// <summary>Animation frame (arms, code, cursor, screen light); set it to draw stills.</summary>
    public int Frame
    {
        get => _frame;
        set
        {
            _frame = value;
            InvalidateVisual();
        }
    }

    private void Resize()
    {
        // +1 row for the ground shadow.
        (int w, int h) = _pose == MascotPose.Side ? (22 + 36, 21) : (36, 21);
        Width = w * Unit;
        Height = h * Unit;
    }

    /// <summary>Mascot blocks (x, y) on an 18x10 grid; used for the tray icon.</summary>
    public static IEnumerable<(int X, int Y)> MascotCells(bool leftArmDown, bool rightArmDown)
    {
        for (var row = 0; row < Body.Length; row++)
            for (var x = 0; x < Body[row].Length; x++)
                if (Body[row][x] == '#')
                    foreach (var y in new[] { row * 2, row * 2 + 1 }) yield return (x, y);
        foreach (var x in new[] { 1, 2 })
            foreach (var y in leftArmDown ? new[] { 6, 7 } : [4, 5]) yield return (x, y);
        foreach (var x in new[] { 15, 16 })
            foreach (var y in rightArmDown ? new[] { 6, 7 } : [4, 5]) yield return (x, y);
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (_pose == MascotPose.Wave)
        {
            var f = Math.Min(_frame, WaveRise.Length - 1);
            var dy = WaveRise[f];
            if (dy <= 0) Fill(dc, Shadow, 5, 20, 26, 1);
            DrawMascot(dc, 0, dy, leftArmY: 8, rightArmY: WaveArm[f], blink: f == WaveBlinkFrame);
        }
        else if (_pose == MascotPose.Lap)
        {
            // Sitting with the laptop on its lap, screen facing it: we see the lid from behind and the
            // screen light on its face. Arms tap at the keyboard behind the lid.
            var beat = _typing ? _frame % 4 : 1; // 0: left hand down, 2: right hand down
            Fill(dc, Shadow, 5, 20, 26, 1);
            DrawMascot(dc, 0, 0, leftArmY: beat == 0 ? 13 : 11, rightArmY: beat == 2 ? 13 : 11);
            Fill(dc, FaceGlow[_typing ? _frame % 2 : 0], 7, 8, 22, 1);
            DrawLidFromBehind(dc, 8, 9);
        }
        else
        {
            Fill(dc, Shadow, 1, 20, 26, 1);
            Fill(dc, Shadow, 22 + 7, 20, 22, 1);
            DrawOpenLaptop(dc, 0, 0);
            DrawMascot(dc, 22, 0, leftArmY: 8, rightArmY: _handUp ? 4 : 8);
        }
    }

    private static void DrawMascot(DrawingContext dc, int ox, int oy, int leftArmY, int rightArmY, bool blink = false)
    {
        // Torso: blocks x3..14, rows 0..7 -> fine x6..29, y0..15.
        Fill(dc, O, ox + 6, oy, 24, 16);
        Fill(dc, OLight, ox + 6, oy, 24, 1);
        Fill(dc, OLight, ox + 6, oy, 1, 15);
        Fill(dc, ODark, ox + 7, oy + 15, 23, 1);
        Fill(dc, ODark, ox + 29, oy + 1, 1, 15);

        // Eyes with a glint.
        foreach (var ex in new[] { 10, 24 })
        {
            if (blink)
            {
                Fill(dc, Eye, ox + ex, oy + 6, 2, 1);
                continue;
            }
            Fill(dc, Eye, ox + ex, oy + 4, 2, 4);
            Fill(dc, Glint, ox + ex, oy + 4, 1, 1);
        }

        // Arms: 4x4 fine at the sides; y 8 is the terminal mascot's pose, 4 is a raised hand.
        DrawArm(dc, ox + 2, oy + leftArmY);
        DrawArm(dc, ox + 30, oy + rightArmY);

        // Legs with darker feet.
        foreach (var lx in LegColumns)
        {
            Fill(dc, O, ox + lx * 2, oy + 16, 2, 4);
            Fill(dc, ODark, ox + lx * 2 + 1, oy + 16, 1, 3);
            Fill(dc, ODark, ox + lx * 2, oy + 19, 2, 1);
        }
    }

    private static void DrawArm(DrawingContext dc, int x, int y)
    {
        Fill(dc, O, x, y, 4, 4);
        Fill(dc, OLight, x, y, 4, 1);
        Fill(dc, ODark, x, y + 3, 4, 1);
    }

    /// <summary>Back of an open lid (20x9, rounded top corners) with hinge and the deck front resting on the lap.</summary>
    private static void DrawLidFromBehind(DrawingContext dc, int x, int y)
    {
        const int w = 20, h = 9;
        Fill(dc, Lid, x + 1, y, w - 2, 1);
        Fill(dc, Lid, x, y + 1, w, h - 1);
        Fill(dc, LidLight, x + 1, y, w - 2, 1);
        Fill(dc, LidLight, x, y + 1, 1, h - 2);
        Fill(dc, LidShade, x + w - 1, y + 1, 1, h - 1);
        Fill(dc, LidShade, x, y + h - 1, w, 1);
        Fill(dc, LidLight, x + w / 2 - 1, y + 3, 2, 2); // logo
        Fill(dc, Hinge, x + 1, y + h, w - 2, 1);
        Fill(dc, Deck, x - 2, y + h + 1, w + 4, 1);
        Fill(dc, DeckEdge, x - 1, y + h + 1, 1, 1);
        Fill(dc, DeckEdge, x + w, y + h + 1, 1, 1);
    }

    /// <summary>Open laptop seen from the front: screen centred over a deck that widens towards the viewer.</summary>
    private void DrawOpenLaptop(DrawingContext dc, int ox, int oy)
    {
        var sx = ox + ScreenX;

        // Lid, bezel, display, webcam.
        Fill(dc, Lid, sx, oy, ScreenW, ScreenH);
        Fill(dc, LidLight, sx, oy, ScreenW, 1);
        Fill(dc, LidShade, sx + ScreenW - 1, oy + 1, 1, ScreenH - 1);
        Fill(dc, Bezel, sx + 1, oy + 1, ScreenW - 2, ScreenH - 2);
        Fill(dc, Display, sx + 2, oy + 2, ScreenW - 4, ScreenH - 4);
        Fill(dc, Cam, sx + ScreenW / 2, oy + 1, 1, 1);

        // Code: five lines, scrolling while typing, with a blinking cursor.
        var scroll = _typing ? _frame / 2 : 0;
        const int lines = 5, maxLen = ScreenW - 6;
        var lastEnd = 0;
        for (var i = 0; i < lines; i++)
        {
            var (indent, segs) = Code[(scroll + i) % Code.Length];
            var x = indent;
            foreach (var (len, color) in segs)
            {
                var visible = Math.Min(len, maxLen - x);
                if (visible <= 0) break;
                Fill(dc, CodeColors[color], sx + 3 + x, oy + 3 + i * 2, visible, 1);
                x += len + 1;
            }
            lastEnd = Math.Min(x, maxLen);
        }
        if (!_typing || _frame % 4 < 2)
            Fill(dc, O, sx + 3 + Math.Min(lastEnd, maxLen - 1), oy + 3 + (lines - 1) * 2, 1, 1);

        // Hinge, then a deck that widens one pixel per row towards the viewer.
        var dy = oy + ScreenH;
        Fill(dc, Hinge, sx + 1, dy, ScreenW - 2, 1);
        for (var r = 0; r < 3; r++)
            Fill(dc, Deck, ox + 3 - r, dy + 1 + r, LaptopWidth - 6 + 2 * r, 1);
        for (var kx = ox + 5; kx < ox + LaptopWidth - 5; kx += 2)
        {
            Fill(dc, Key, kx, dy + 1, 1, 1);
            Fill(dc, Key, kx + 1, dy + 2, 1, 1);
        }
        Fill(dc, Pad, ox + 11, dy + 3, 6, 1);
        Fill(dc, DeckEdge, ox, dy + 4, LaptopWidth, 1);
    }

    private static void Fill(DrawingContext dc, Brush brush, int x, int y, int w, int h)
    {
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(brush, null, new Rect(x * Unit, y * Unit, w * Unit, h * Unit));
    }

    private static Brush B(byte r, byte g, byte b) => Freeze(new SolidColorBrush(Color.FromRgb(r, g, b)));

    private static Brush Freeze(Brush b)
    {
        b.Freeze();
        return b;
    }
}
