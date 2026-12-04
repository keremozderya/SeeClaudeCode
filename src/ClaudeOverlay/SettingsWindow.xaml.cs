using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ClaudeOverlay.Core;

namespace ClaudeOverlay;

/// <summary>Small settings window. Every change is applied and saved at once through <c>onChange</c>.</summary>
public partial class SettingsWindow : Window
{
    private static readonly Brush LabelBrush = Frozen(Color.FromRgb(0xE8, 0xE6, 0xE3));

    private readonly Action<Preferences> _onChange;
    private readonly Func<bool> _startsWithWindows;
    private readonly Action<bool> _setStartsWithWindows;
    private Preferences _prefs;

    public SettingsWindow(Preferences prefs, Action<Preferences> onChange, Func<bool> startsWithWindows,
                          Action<bool> setStartsWithWindows, Action resetPosition, Action? uninstall = null)
    {
        InitializeComponent();
        (_prefs, _onChange, _startsWithWindows, _setStartsWithWindows) = (prefs, onChange, startsWithWindows, setStartsWithWindows);
        TitleBar.MouseLeftButtonDown += (_, _) => DragMove();
        CloseButton.Click += (_, _) => Close();
        ResetButton.Click += (_, _) => resetPosition();
        UninstallButton.Visibility = uninstall is null ? Visibility.Collapsed : Visibility.Visible;
        UninstallButton.Click += (_, _) =>
        {
            var answer = MessageBox.Show(this,
                L("SeeClaudeCode kaldırılsın mı? Claude Code hook'ları silinir (settings.json önce yedeklenir), açılış kısayolu ve program klasörü kaldırılır.",
                  "Uninstall SeeClaudeCode? Its Claude Code hooks are removed (settings.json is backed up first), along with the startup shortcut and the program folder."),
                "SeeClaudeCode", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes) uninstall?.Invoke();
        };
        Build();
    }

    /// <summary>(Re)creates every row in the current language.</summary>
    private void Build()
    {
        Heading.Text = L("SeeClaudeCode ayarları", "SeeClaudeCode settings");
        ResetButton.Content = L("Konumu sıfırla", "Reset position");
        UninstallButton.Content = L("Kaldır", "Uninstall");
        Note.Text = $"{Installation.VersionText} · " + L("Değişiklikler hemen uygulanır", "Changes apply right away");
        Rows.Children.Clear();
        Rows.RowDefinitions.Clear();

        AddRow(L("Tam ekranda", "Over full screen"), Choice(_prefs.Fullscreen,
            [(FullscreenMode.Always, L("Her zaman", "Always")),
             (FullscreenMode.OnlyAlerts, L("Sadece soru/bitti", "Only questions/done")),
             (FullscreenMode.Hide, L("Gizle", "Hide"))],
            v => Change(_prefs with { Fullscreen = v })));
        AddRow(L("Çalışırken görünsün", "Show while working"),
            Switch(_prefs.ShowWhileWorking, v => Change(_prefs with { ShowWhileWorking = v })));
        AddRow(L("\"Bitti\" kaybolsun", "Hide \"Done\""), Choice(_prefs.DoneDismiss,
            [(DoneDismiss.OnClick, L("Tıklayınca", "On click")),
             (DoneDismiss.After5Minutes, L("5 dk sonra", "After 5 min"))],
            v => Change(_prefs with { DoneDismiss = v })));
        AddRow(L("Soru gelince ses", "Sound on question"),
            Switch(_prefs.SoundOnQuestion, v => Change(_prefs with { SoundOnQuestion = v })));
        AddRow(L("Bitince ses", "Sound when done"),
            Switch(_prefs.SoundOnDone, v => Change(_prefs with { SoundOnDone = v })));
        AddRow(L("Boyut", "Size"), Choice(_prefs.Size,
            [(OverlaySize.Small, L("Küçük", "Small")),
             (OverlaySize.Normal, L("Normal", "Normal")),
             (OverlaySize.Large, L("Büyük", "Large"))],
            v => Change(_prefs with { Size = v })));
        AddRow(L("Dil", "Language"), Choice(_prefs.Language,
            [(LanguagePref.Auto, L("Otomatik", "Automatic")),
             (LanguagePref.Turkish, "Türkçe"),
             (LanguagePref.English, "English")],
            v =>
            {
                Change(_prefs with { Language = v });
                Dispatcher.BeginInvoke(Build); // relabel in the new language
            }));
        AddRow(L("Otomatik güncelle", "Automatic updates"),
            Switch(_prefs.AutoUpdate, v => Change(_prefs with { AutoUpdate = v })));
        AddRow(L("Windows ile başlasın", "Start with Windows"),
            Switch(_startsWithWindows(), v => _setStartsWithWindows(v)));
    }

    private void Change(Preferences next)
    {
        _prefs = next;
        _onChange(next);
    }

    private void AddRow(string label, UIElement control)
    {
        var row = Rows.RowDefinitions.Count;
        Rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var text = new TextBlock
        {
            Text = label,
            Foreground = LabelBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 6, 16, 6),
        };
        Grid.SetRow(text, row);
        Grid.SetRow(control, row);
        Grid.SetColumn(control, 1);
        Rows.Children.Add(text);
        Rows.Children.Add(control);
    }

    private StackPanel Choice<T>(T current, (T Value, string Label)[] options, Action<T> onPick) where T : struct, Enum
    {
        var group = Guid.NewGuid().ToString();
        var panel = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var (value, label) in options)
        {
            var button = new RadioButton
            {
                Content = label,
                GroupName = group,
                IsChecked = EqualityComparer<T>.Default.Equals(value, current),
                Style = (Style)FindResource("Seg"),
            };
            button.Checked += (_, _) => onPick(value);
            panel.Children.Add(button);
        }
        return panel;
    }

    private CheckBox Switch(bool current, Action<bool> onToggle)
    {
        var box = new CheckBox
        {
            IsChecked = current,
            Style = (Style)FindResource("Switch"),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        box.Checked += (_, _) => onToggle(true);
        box.Unchecked += (_, _) => onToggle(false);
        return box;
    }

    private static string L(string turkish, string english) => Texts.Current == Texts.Turkish ? turkish : english;

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
