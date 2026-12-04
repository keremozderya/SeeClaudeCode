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
    private SettingsWindow? _settings;
    private Preferences _prefs = new();

    private static readonly string PrefsFile = Path.Combine(AppContext.BaseDirectory, "preferences.json");
    private static string WindowsLanguage => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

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

        _prefs = Preferences.Load(PrefsFile);
        Texts.Current = _prefs.TextsFor(WindowsLanguage);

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
        _window = new OverlayWindow(tracker) { Preferences = _prefs };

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

        _tray = new TrayIcon(OpenSettings, _window.ResetPosition, () => Shutdown());

        var prune = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        prune.Tick += (_, _) =>
        {
            tracker.PruneStale(TimeSpan.FromMinutes(30), TimeSpan.FromHours(12));
            if (_prefs.DoneDismiss == DoneDismiss.After5Minutes) tracker.DismissDoneOlderThan(Preferences.AutoDismissAfter);
        };
        prune.Start();
    }

    private void OpenSettings()
    {
        if (_settings is { IsLoaded: true })
        {
            _settings.Activate();
            return;
        }
        _settings = new SettingsWindow(_prefs, ApplyPreferences, () => StartupShortcut.Exists, StartupShortcut.Set,
                                       () => _window?.ResetPosition());
        _settings.Show();
        _settings.Activate();
    }

    private void ApplyPreferences(Preferences prefs)
    {
        _prefs = prefs;
        try { prefs.Save(PrefsFile); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { LogError(ex); }
        Texts.Current = prefs.TextsFor(WindowsLanguage);
        _tray?.UpdateTexts();
        if (_window is not null) _window.Preferences = prefs;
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
