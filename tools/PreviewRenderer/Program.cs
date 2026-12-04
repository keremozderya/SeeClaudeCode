using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ClaudeOverlay;
using ClaudeOverlay.Core;

namespace PreviewRenderer;

/// <summary>
/// Renders the README images from the real <see cref="OverlayView"/> fed with made-up chats:
///   docs/images/demo.gif   - a looping story: hello, working, two questions, done while another chat works
///   docs/images/states.png - working / asking / done side by side
///   docs/images/settings.png - the settings window
/// Usage: dotnet run --project tools/PreviewRenderer -- [output dir]
/// </summary>
public static class Program
{
    private const double Scale = 2;          // render at 192 DPI: crisp text, mascot blocks on whole pixels
    private const int FrameDelay = 18;       // centiseconds, same pace as the app (180 ms)
    private const double Margin = 24;
    private static readonly Brush Background = Frozen(Color.FromRgb(0x4A, 0x67, 0x94));
    private static readonly Brush CaptionBrush = Frozen(Color.FromRgb(0xF4, 0xF3, 0xF1));

    private static readonly Dictionary<string, string> Titles = new()
    {
        ["web"] = "Fix login redirect",
        ["docs"] = "Write API docs",
    };

    [STAThread]
    public static void Main(string[] args)
    {
        var outDir = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine("docs", "images"));
        Directory.CreateDirectory(outDir);
        _ = new Application(); // registers pack:// URIs so the view's XAML can load
        Texts.Current = Texts.English;

        var tracker = new SessionTracker(() => DateTime.UtcNow, path => path is null ? null : Titles.GetValueOrDefault(path));
        var view = new OverlayView { AnimatePulse = false };
        var scenes = new List<(string Name, Action Step, int Frames)>
        {
            ("working", () =>
            {
                tracker.Apply(Ev("web", HookKind.UserPromptSubmit));
                tracker.Apply(Ev("docs", HookKind.UserPromptSubmit));
            }, 16),
            ("approval", () => tracker.Apply(Ev("web", HookKind.PermissionRequest, "Bash") with { ToolDetail = "git push origin main" }), 12),
            ("two-questions", () => tracker.Apply(Ev("docs", HookKind.PreToolUse, "AskUserQuestion") with
            {
                Questions = ["Should the examples use curl or Python?"],
            }), 16),
            ("answered", () =>
            {
                tracker.Apply(Ev("web", HookKind.PostToolUse, "Bash"));
                tracker.Apply(Ev("docs", HookKind.PostToolUse, "AskUserQuestion"));
            }, 10),
            ("done-while-working", () => tracker.Apply(Ev("docs", HookKind.Stop)), 16),
            ("all-done", () => tracker.Apply(Ev("web", HookKind.Stop)), 12),
        };

        // Lay out every scene once to find a canvas that fits them all.
        var stills = new Dictionary<string, (IReadOnlyList<SessionInfo> Sessions, SessionStatus Top, bool Working)>();
        foreach (var (name, step, _) in scenes)
        {
            step();
            stills[name] = (tracker.Sessions, tracker.Top!.Value, tracker.AnyWorking);
        }
        var canvas = stills.Values.Select(s => Measure(view, s)).Aggregate((a, b) => new Size(Math.Max(a.Width, b.Width), Math.Max(a.Height, b.Height)));
        canvas = new Size(Math.Ceiling(canvas.Width + 2 * Margin), Math.Ceiling(canvas.Height + 2 * Margin));

        var frames = new List<(BitmapSource Image, int Delay)>();

        // The hello animation played at logon, after an update or an install.
        view.ShowHello(Texts.Current.Hello);
        view.MascotView.StopAnimation();
        for (var f = 0; f < MascotView.WaveFrameCount; f++)
        {
            view.MascotView.Frame = f;
            var last = f == MascotView.WaveFrameCount - 1;
            frames.Add((Render(view, canvas, caption: null), last ? 70 : MascotView.WaveFrameMs / 10));
        }
        var tick = 0;
        foreach (var (name, _, count) in scenes)
        {
            var s = stills[name];
            view.Update(s.Sessions, s.Top, s.Working);
            view.MascotView.StopAnimation();
            if (s.Working && s.Top != SessionStatus.Asking)
            {
                for (var i = 0; i < count; i++)
                {
                    view.MascotView.Frame = tick++;
                    frames.Add((Render(view, canvas, caption: null), FrameDelay));
                }
            }
            else
            {
                // Nothing moves: one frame held for the whole scene keeps the file small.
                view.MascotView.Frame = 0;
                frames.Add((Render(view, canvas, caption: null), FrameDelay * count));
            }
        }
        var gifPath = Path.Combine(outDir, "demo.gif");
        GifWriter.Write(gifPath, frames);
        Console.WriteLine($"{gifPath}: {frames.Count} frames, {new FileInfo(gifPath).Length / 1024} KB");

        var panels = new[] { ("working", "Working"), ("two-questions", "Asking"), ("done-while-working", "Done (other chat still working)") }
            .Select(p =>
            {
                var s = stills[p.Item1];
                view.Update(s.Sessions, s.Top, s.Working);
                view.MascotView.StopAnimation();
                view.MascotView.Frame = 0;
                return Render(view, canvas, p.Item2);
            })
            .ToList();
        var pngPath = Path.Combine(outDir, "states.png");
        SavePng(pngPath, SideBySide(panels));
        Console.WriteLine($"{pngPath}: {new FileInfo(pngPath).Length / 1024} KB");

        foreach (var (lang, texts) in new[] { ("", Texts.English), ("-tr", Texts.Turkish) })
        {
            Texts.Current = texts;
            var settings = new SettingsWindow(new Preferences(), _ => { }, () => true, _ => { }, () => { });
            var content = (FrameworkElement)settings.Content;
            settings.Content = null;
            var settingsPath = Path.Combine(lang == "" ? outDir : Path.GetTempPath(), $"settings{lang}.png");
            SavePng(settingsPath, RenderElement(content));
            Console.WriteLine(settingsPath);
        }
        Texts.Current = Texts.English;

        foreach (var (i, f) in new[] { 0, 16, 18, 30 }.Where(i => i < frames.Count).Select(i => (i, frames[i].Image)))
            SavePng(Path.Combine(Path.GetTempPath(), $"seeclaudecode-frame-{i}.png"), f);
    }

    private static HookEvent Ev(string chat, HookKind kind, string? tool = null) =>
        new(chat, $"C:/dev/{chat}", kind, tool, null, null) { TranscriptPath = chat };

    private static Size Measure(OverlayView view, (IReadOnlyList<SessionInfo> Sessions, SessionStatus Top, bool Working) s)
    {
        view.Update(s.Sessions, s.Top, s.Working);
        if (view.Parent is Panel old) old.Children.Remove(view);
        view.Margin = new Thickness(0);
        view.HorizontalAlignment = HorizontalAlignment.Right;
        view.VerticalAlignment = VerticalAlignment.Bottom;
        var probe = new Grid { Width = 2000, Height = 2000 };
        probe.Children.Add(view);
        probe.Measure(new Size(2000, 2000));
        probe.Arrange(new Rect(0, 0, 2000, 2000));
        probe.UpdateLayout();
        var size = new Size(view.ActualWidth, view.ActualHeight);
        probe.Children.Clear();
        return size;
    }

    /// <summary>The view on a plain backdrop, anchored bottom-right like on screen, with an optional caption.</summary>
    private static BitmapSource Render(OverlayView view, Size canvas, string? caption)
    {
        var height = canvas.Height + (caption is null ? 0 : 36);
        var root = new Grid { Width = canvas.Width, Height = height, Background = Background };
        if (view.Parent is Panel old) old.Children.Remove(view);
        view.HorizontalAlignment = HorizontalAlignment.Right;
        view.VerticalAlignment = VerticalAlignment.Bottom;
        view.Margin = new Thickness(Margin, Margin, Margin, Margin + (caption is null ? 0 : 36));
        root.Children.Add(view);
        if (caption is not null)
        {
            root.Children.Add(new TextBlock
            {
                Text = caption,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 15,
                FontWeight = FontWeights.SemiBold,
                Foreground = CaptionBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                Margin = new Thickness(0, 0, 0, 16),
            });
        }
        root.Measure(new Size(canvas.Width, height));
        root.Arrange(new Rect(0, 0, canvas.Width, height));
        root.UpdateLayout();

        var bmp = new RenderTargetBitmap((int)(canvas.Width * Scale), (int)(height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(root);
        bmp.Freeze();
        root.Children.Clear();
        return bmp;
    }

    /// <summary>Any element on the backdrop with a margin around it.</summary>
    private static BitmapSource RenderElement(FrameworkElement element)
    {
        var root = new Grid { Background = Background };
        element.Margin = new Thickness(Margin);
        root.Children.Add(element);
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var size = root.DesiredSize;
        root.Arrange(new Rect(size));
        root.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)Math.Ceiling(size.Width * Scale), (int)Math.Ceiling(size.Height * Scale), 96 * Scale, 96 * Scale, PixelFormats.Pbgra32);
        bmp.Render(root);
        return bmp;
    }

    private static BitmapSource SideBySide(IReadOnlyList<BitmapSource> panels)
    {
        const double gap = 2;
        var w = panels.Sum(p => p.PixelWidth) + gap * (panels.Count - 1);
        var h = panels.Max(p => p.PixelHeight);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            dc.DrawRectangle(Frozen(Color.FromRgb(0x2B, 0x3A, 0x52)), null, new Rect(0, 0, w, h));
            double x = 0;
            foreach (var p in panels)
            {
                dc.DrawImage(p, new Rect(x, 0, p.PixelWidth, p.PixelHeight));
                x += p.PixelWidth + gap;
            }
        }
        var bmp = new RenderTargetBitmap((int)w, (int)h, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        return bmp;
    }

    private static void SavePng(string path, BitmapSource image)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(image));
        using var f = File.Create(path);
        enc.Save(f);
    }

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
