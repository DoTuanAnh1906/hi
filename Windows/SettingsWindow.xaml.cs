using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ExacodeQuickRevise.Services;

namespace ExacodeQuickRevise.Windows;

public partial class SettingsWindow : Window
{
    public event Action? Saved;
    public event Action? QuitRequested;

    private readonly AppConfig _cfg;
    private readonly AiClient _ai = new();
    private string _hotkey;
    private bool _recording;

    public SettingsWindow(AppConfig cfg, ImageSource icon)
    {
        InitializeComponent();
        _cfg = cfg;
        _hotkey = cfg.Hotkey;

        Title = $"{AppInfo.Name} — Settings";
        TitleText.Text = Title;
        TitleIcon.Source = icon;
        AboutIcon.Source = icon;
        VersionText.Text = $"Version {AppInfo.Version}  ·  by {AppInfo.Author}";

        KeyPassword.Password = cfg.ApiKey;
        KeyPlain.Text = cfg.ApiKey;
        EnvNote.Visibility = cfg.KeyFromEnv ? Visibility.Visible : Visibility.Collapsed;

        ThemeCombo.SelectedIndex = cfg.Theme switch { "light" => 1, "dark" => 2, _ => 0 };
        HotkeyButton.Content = _hotkey;
        StartupToggle.IsChecked = cfg.LaunchAtStartup;
        GrammarToggle.IsChecked = cfg.Variants.GetValueOrDefault("grammar", true);
        TechnicalToggle.IsChecked = cfg.Variants.GetValueOrDefault("technical", true);
        NaturalToggle.IsChecked = cfg.Variants.GetValueOrDefault("natural", true);
        AutoCopyToggle.IsChecked = cfg.AutoCopyFirst;

        NavBox.SelectedIndex = 0;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowEffects.EnableRoundedCorners(this);
    }

    // --- title bar --------------------------------------------------------
    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Quit_Click(object sender, RoutedEventArgs e) => QuitRequested?.Invoke();

    // --- nav --------------------------------------------------------------
    private void Nav_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (ApiPanel is null) return;  // during init
        ApiPanel.Visibility = NavBox.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
        BehaviorPanel.Visibility = NavBox.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
        AboutPanel.Visibility = NavBox.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

        // About is read-only: replace Cancel/Apply/Save with a single Close.
        bool about = NavBox.SelectedIndex == 2;
        CancelButton.Visibility = ApplyButton.Visibility = SaveButton.Visibility =
            about ? Visibility.Collapsed : Visibility.Visible;
        CloseFooterButton.Visibility = about ? Visibility.Visible : Visibility.Collapsed;
    }

    // --- key show/hide ----------------------------------------------------
    private void ShowKey_Toggled(object sender, RoutedEventArgs e)
    {
        if (ShowKey.IsChecked == true)
        {
            KeyPlain.Text = KeyPassword.Password;
            KeyPlain.Visibility = Visibility.Visible;
            KeyPassword.Visibility = Visibility.Collapsed;
        }
        else
        {
            KeyPassword.Password = KeyPlain.Text;
            KeyPassword.Visibility = Visibility.Visible;
            KeyPlain.Visibility = Visibility.Collapsed;
        }
    }

    private string CurrentKey() =>
        (ShowKey.IsChecked == true ? KeyPlain.Text : KeyPassword.Password).Trim();

    // --- hotkey recorder --------------------------------------------------
    private void Hotkey_Click(object sender, RoutedEventArgs e)
    {
        _recording = true;
        HotkeyButton.Content = "Press keys…";
        HotkeyButton.Focus();
    }

    private void Hotkey_KeyDown(object sender, KeyEventArgs e)
    {
        if (!_recording) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
            return;

        var parts = new List<string>();
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("ctrl");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("alt");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("shift");
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("win");
        parts.Add(key.ToString().ToLowerInvariant());

        _hotkey = string.Join("+", parts);
        HotkeyButton.Content = _hotkey;
        _recording = false;
        e.Handled = true;
    }

    // --- actions ----------------------------------------------------------
    private void ApplyToConfig()
    {
        _cfg.ApiKey = CurrentKey();
        _cfg.Hotkey = _hotkey;
        _cfg.Theme = ThemeCombo.SelectedIndex switch { 1 => "light", 2 => "dark", _ => "system" };
        _cfg.LaunchAtStartup = StartupToggle.IsChecked == true;
        _cfg.AutoCopyFirst = AutoCopyToggle.IsChecked == true;
        _cfg.Variants = new Dictionary<string, bool>
        {
            ["grammar"] = GrammarToggle.IsChecked == true,
            ["technical"] = TechnicalToggle.IsChecked == true,
            ["natural"] = NaturalToggle.IsChecked == true,
        };
    }

    private async void Test_Click(object sender, RoutedEventArgs e)
    {
        var probe = AppConfig.Load();
        probe.ApiKey = CurrentKey();
        TestStatus.Text = "Testing…";
        TestButton.IsEnabled = false;
        var (ok, msg) = await _ai.TestConnectionAsync(probe);
        TestButton.IsEnabled = true;
        TestStatus.Text = ok ? "✓ " + msg : "✗ Failed: " + Truncate(msg, 80);
        TestStatus.Foreground = (Brush)FindResource(ok ? "Success" : "Danger");
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        ApplyChanges();
        Close();
    }

    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        ApplyChanges();
        // The window stays open, so confirm the apply on the button itself.
        ApplyButton.Content = "Applied ✓";
        ApplyButton.IsEnabled = false;
        await Task.Delay(1200);
        ApplyButton.Content = "Apply";
        ApplyButton.IsEnabled = true;
    }

    /// <summary>Persist the current UI state and push it live (theme, hotkey, tray) without closing.</summary>
    private void ApplyChanges()
    {
        ApplyToConfig();
        try { StartupManager.Set(_cfg.LaunchAtStartup); }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Startup"); }
        _cfg.Save();
        Saved?.Invoke();
    }

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n];
}
