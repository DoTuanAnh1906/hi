using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ExacodeQuickRevise.Services;

namespace ExacodeQuickRevise.Windows;

public partial class WelcomeWindow : Window
{
    private readonly AppConfig _cfg;
    private readonly AiClient _ai = new();

    public WelcomeWindow(AppConfig cfg, ImageSource icon)
    {
        InitializeComponent();
        _cfg = cfg;
        Title = $"Welcome to {AppInfo.Name}";
        TitleText.Text = Title;
        TitleIcon.Source = icon;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        WindowEffects.EnableRoundedCorners(this);
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private async void Verify_Click(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Password.Trim();
        if (string.IsNullOrEmpty(key))
        {
            SetStatus("Please paste your API key first.", "Danger");
            return;
        }
        SetStatus("Verifying…", "Muted");
        VerifyButton.IsEnabled = false;

        var probe = AppConfig.Load();
        probe.ApiKey = key;
        var (ok, msg) = await _ai.TestConnectionAsync(probe);
        VerifyButton.IsEnabled = true;

        if (ok)
        {
            _cfg.ApiKey = key;
            _cfg.Save();
            SetStatus("✓ Connected — " + _cfg.Model, "Success");
            DialogResult = true;
            Close();
        }
        else
        {
            SetStatus("✗ Couldn't connect: " + (msg.Length <= 80 ? msg : msg[..80]), "Danger");
        }
    }

    private void SetStatus(string text, string brushKey)
    {
        Status.Text = text;
        Status.Foreground = (Brush)FindResource(brushKey);
    }
}
