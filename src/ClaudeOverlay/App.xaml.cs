using System.IO;
using System.Net;
using System.Windows;
using System.Windows.Threading;
using ClaudeOverlay.Core;

namespace ClaudeOverlay;

public partial class App : Application
{
    private const string MutexName = @"Local\SeeClaudeCode.SingleInstance";

    private Mutex? _mutex;
    private EventServer? _server;
    private TrayIcon? _tray;
    private OverlayWindow? _window;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // The mascot is a few rectangles; software rendering avoids loading a GPU device (~60-100 MB).
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        if (e.Args.Length > 0)
        {
            Shutdown(RunCli(e.Args));
            return;
        }

        Texts.Current = Texts.For(System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        if (!createdNew)
        {
            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            LogError(args.Exception);
            args.Handled = true;
        };

        var tracker = new SessionTracker(() => DateTime.UtcNow, TranscriptTitle.Read);
        _window = new OverlayWindow(tracker);

        _server = new EventServer(OverlayConfig.Port, body => Dispatcher.BeginInvoke(() =>
        {
            if (HookEvent.Parse(body) is { } ev) tracker.Apply(ev);
        }));
        try
        {
            _server.Start();
        }
        catch (HttpListenerException)
        {
            Shutdown(0);
            return;
        }

        _tray = new TrayIcon(_window.ResetPosition, () => Shutdown());

        var prune = new DispatcherTimer { Interval = TimeSpan.FromSeconds(60) };
        prune.Tick += (_, _) => tracker.PruneStale(TimeSpan.FromMinutes(30), TimeSpan.FromHours(12));
        prune.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _server?.Dispose();
        _tray?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private static void LogError(Exception ex)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "SeeClaudeCode.log"), $"{DateTime.Now:O} {ex}\n");
        }
        catch (IOException) { }
    }

    /// <summary>--install-hooks / --uninstall-hooks [settingsPath]. Returns the process exit code.</summary>
    private static int RunCli(string[] args)
    {
        var path = args.Length > 1
            ? args[1]
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude", "settings.json");
        try
        {
            switch (args[0])
            {
                case "--install-hooks":
                    HooksInstaller.InstallFile(path);
                    return 0;
                case "--uninstall-hooks":
                    HooksInstaller.UninstallFile(path);
                    return 0;
                default:
                    Console.Error.WriteLine($"Unknown argument: {args[0]}");
                    return 1;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }
    }
}
