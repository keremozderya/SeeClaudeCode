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
    private UpdateService? _updates;
    private Preferences _prefs = new();

    private static readonly string PrefsFile = Path.Combine(AppContext.BaseDirectory, "preferences.json");
    private static string WindowsLanguage => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // The mascot is a few rectangles; software rendering avoids loading a GPU device (~60-100 MB).
        System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;

        // Start reasons the app itself passes; anything else is a command (--install-hooks ...).
        string[] startFlags = ["--after-update", StartupShortcut.StartupArgument, Installation.InstalledArgument];
        var afterUpdate = e.Args.Contains("--after-update");
        var greet = e.Args.Length > 0 && e.Args.All(startFlags.Contains);
        if (e.Args.Length > 0 && !greet)
        {
            Shutdown(RunCli(e.Args));
            return;
        }
        ExeSwap.Cleanup(Installation.RunningExe);

        _prefs = Preferences.Load(PrefsFile);
        Texts.Current = _prefs.TextsFor(WindowsLanguage);

        // The downloaded exe installs itself first; the installed copy is what runs.
        if (!Installation.IsInstalledCopy && !Installation.IsDevBuild)
        {
            var install = new InstallWindow();
            install.Closed += (_, _) => Shutdown(0);
            install.Show();
            return;
        }

        // After an update the old process may still be exiting: wait for it to let go.
        if (!TryTakeMutex(afterUpdate ? TimeSpan.FromSeconds(15) : TimeSpan.Zero))
        {
            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            LogError(args.Exception);
            args.Handled = true;
        };

        var tracker = new SessionTracker(() => DateTime.UtcNow, TranscriptTitle.Read, p => TranscriptTail.LastAssistantText(p));
        _window = new OverlayWindow(tracker) { Preferences = _prefs };

        // pid: the Claude Code process that ran the hook, used to bring a terminal chat to the front.
        _server = new EventServer(OverlayConfig.Port, (body, pid) => Dispatcher.BeginInvoke(() =>
        {
            if (HookEvent.Parse(body) is not { } parsed) return;
            var ev = parsed with { Pid = pid };
            EventLog.Write(ev);
            tracker.Apply(ev);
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
        // At logon, after an update or an install, say hello: starting is otherwise invisible until
        // Claude Code does something.
        if (greet) _window.Greet(Texts.Current.Hello);

        // Shortcuts made by older versions start without --startup: refresh them.
        if (Installation.IsInstalledCopy && StartupShortcut.Exists) StartupShortcut.Set(true, Installation.ExePath);

        // Hooks written by an older version (e.g. without ?pid=) are rewritten to the current command.
        if (Installation.IsInstalledCopy) RefreshHooks();
        if (Installation.IsInstalledCopy)
            // Restarting loses only "working" state, which the next hook event brings back; questions
            // and unseen "Done" would be lost, so wait while there are any.
            _updates = new UpdateService(() => _prefs, () => tracker.Top is null or SessionStatus.Working, () => Shutdown());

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
        _settings = new SettingsWindow(_prefs, ApplyPreferences, () => StartupShortcut.Exists, v => StartupShortcut.Set(v),
                                       () => _window?.ResetPosition(),
                                       Installation.IsInstalledCopy ? Uninstall : null);
        _settings.Show();
        _settings.Activate();
    }

    private static void RefreshHooks()
    {
        try
        {
            if (File.Exists(Installation.ClaudeSettingsPath)
                && HooksInstaller.NeedsUpdate(File.ReadAllText(Installation.ClaudeSettingsPath)))
                HooksInstaller.InstallFile(Installation.ClaudeSettingsPath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            LogError(ex);
        }
    }

    private void Uninstall()
    {
        try
        {
            Installation.Uninstall();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or System.ComponentModel.Win32Exception)
        {
            LogError(ex);
            MessageBox.Show(ex.Message, "SeeClaudeCode", MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }
        Shutdown();
    }

    private bool TryTakeMutex(TimeSpan wait)
    {
        var until = DateTime.UtcNow + wait;
        while (true)
        {
            _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
            if (createdNew) return true;
            _mutex.Dispose();
            _mutex = null;
            if (DateTime.UtcNow >= until) return false;
            Thread.Sleep(500);
        }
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
        _updates?.Dispose();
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
        var path = args.Length > 1 ? args[1] : Installation.ClaudeSettingsPath;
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
