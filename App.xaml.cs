using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ExacodePowerToys.Services;
using ExacodePowerToys.Windows;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace ExacodePowerToys;

public partial class App : Application
{
    private Mutex? _mutex;
    private AppConfig _cfg = null!;
    private readonly AiClient _ai = new();
    private HotkeyService _hotkey = null!;
    private SuggestionPopup _popup = null!;

    private Forms.NotifyIcon _tray = null!;
    private Drawing.Icon _iconBlue = null!;
    private Drawing.Icon _iconBlack = null!;
    private ImageSource _windowIcon = null!;
    private SettingsWindow? _settings;

    private string _lastOriginal = "";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, "ExacodePowerToys_SingleInstance", out bool isNew);
        if (!isNew) { Shutdown(); return; }

        _cfg = AppConfig.Load();
        ThemeManager.Apply(_cfg.Theme);

        _iconBlue = new Drawing.Icon(IconPath("blue", 32));
        _iconBlack = new Drawing.Icon(IconPath("black", 32));
        _windowIcon = new BitmapImage(new Uri(IconPath("blue", 256)));

        _popup = new SuggestionPopup
        {
            OnReplace = ReplaceText,
            OnRegenerate = Regenerate,
            OnDismissed = MemoryTrimmer.RequestTrim,  // give idle RAM back when the popup closes
        };
        _popup.Prewarm();  // warm the layered window so the first show is instant

        BuildTray();

        _hotkey = new HotkeyService();
        _hotkey.Pressed += OnHotkey;
        _hotkey.Register(_cfg.Hotkey);

        if (_cfg.NeedsSetup()) OpenWelcome();
        ValidateKey();
    }

    // --- tray -------------------------------------------------------------
    private void BuildTray()
    {
        _tray = new Forms.NotifyIcon
        {
            Icon = _iconBlack,
            Visible = true,
            Text = AppInfo.Name,
        };
        // No right-click menu window: a click with either button opens the app.
        _tray.MouseClick += (_, _) => OpenSettings();
    }

    private void SetStatusIcon(string color) => _tray.Icon = color == "blue" ? _iconBlue : _iconBlack;

    private async void ValidateKey()
    {
        if (_cfg.NeedsSetup()) { SetStatusIcon("black"); return; }
        SetStatusIcon("black");  // checking
        var (ok, _) = await _ai.TestConnectionAsync(_cfg);
        SetStatusIcon(ok ? "blue" : "black");
    }

    // --- hotkey flow ------------------------------------------------------
    private void OnHotkey()
    {
        if (_cfg.NeedsSetup()) { OpenWelcome(); return; }

        // Show the popup immediately so it feels instant, then capture the selection
        // on a background STA thread so this (UI) thread keeps pumping messages —
        // otherwise the source app blocks on the clipboard hand-off and hangs.
        _popup.ShowLoading();
        _ = CaptureAndRunAsync();
    }

    private async Task CaptureAndRunAsync()
    {
        var (text, _, _) = await TextCapture.CaptureSelectionAsync();
        if (string.IsNullOrWhiteSpace(text))
        {
            _popup.Hide();
            _tray.ShowBalloonTip(2500, AppInfo.Name,
                "No text was selected. Highlight some text first, then press the hotkey.",
                Forms.ToolTipIcon.Info);
            return;
        }
        _lastOriginal = text;
        RunAi(text);
    }

    private async void RunAi(string text)
    {
        try
        {
            var suggestions = await _ai.GetSuggestionsAsync(text, _cfg);
            _popup.ShowSuggestions(text, suggestions, _cfg);
            if (_cfg.AutoCopyFirst)
            {
                bool translate = AiClient.LooksNonEnglish(text);
                foreach (var (key, _) in AiClient.VariantOrder)
                {
                    if (!_cfg.Variants.GetValueOrDefault(key, true)) continue;
                    var v = suggestions[key];
                    if (string.IsNullOrWhiteSpace(v)) continue;
                    Clipboard.SetText(v);
                    _tray.ShowBalloonTip(1500, AppInfo.Name, $"Copied: {AiClient.LabelFor(key, translate)}", Forms.ToolTipIcon.Info);
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            _popup.ShowError("API error: " + ex.Message);
        }
    }

    private void Regenerate()
    {
        if (string.IsNullOrEmpty(_lastOriginal)) return;
        _popup.ShowLoading();
        RunAi(_lastOriginal);
    }

    private async void ReplaceText(string text)
    {
        // The popup never takes focus (WS_EX_NOACTIVATE), so the source app still holds it;
        // a short delay lets modifiers release, then the paste runs on a background STA
        // thread so the source app's clipboard hand-off never blocks our UI thread.
        await Task.Delay(120);
        await TextCapture.ReplaceSelectionAsync(text);
    }

    // --- windows ----------------------------------------------------------
    private void OpenSettings()
    {
        if (_settings is not null)  // reuse the open window instead of stacking copies
        {
            if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
            _settings.Activate();
            return;
        }
        _settings = new SettingsWindow(_cfg, _windowIcon);
        _settings.Saved += OnSettingsSaved;
        _settings.QuitRequested += QuitApp;
        _settings.Closed += (_, _) => { _settings = null; MemoryTrimmer.RequestTrim(); };
        _settings.Show();
        _settings.Activate();
    }

    private void OnSettingsSaved()
    {
        ThemeManager.Apply(_cfg.Theme);
        _hotkey.Register(_cfg.Hotkey);
        ValidateKey();
    }

    private void OpenWelcome()
    {
        var dlg = new WelcomeWindow(_cfg, _windowIcon);
        dlg.ShowDialog();
        ValidateKey();
    }

    private void QuitApp()
    {
        _tray.Visible = false;
        _tray.Dispose();
        _hotkey.Dispose();
        _iconBlue.Dispose();
        _iconBlack.Dispose();
        Shutdown();
    }

    private static string IconPath(string color, int size) =>
        Path.Combine(AppContext.BaseDirectory, "Assets", "icons", $"{color}-{size}.ico");
}
