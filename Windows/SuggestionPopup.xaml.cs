using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using ExacodePowerToys.Services;

namespace ExacodePowerToys.Windows;

public partial class SuggestionPopup : Window
{
    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr hWnd, int nIndex);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);
    private const int GWL_EXSTYLE = -20, WS_EX_NOACTIVATE = 0x08000000;

    public Action<string>? OnReplace;
    public Action? OnRegenerate;
    public Action? OnDismissed;

    private string _original = "";

    public SuggestionPopup()
    {
        InitializeComponent();
        IsVisibleChanged += OnVisibleChanged;
    }

    /// <summary>
    /// When the popup is dismissed, drop its content so the built visual tree and the
    /// (potentially large) suggestion strings become collectable immediately instead of
    /// lingering until the next show — then let the app trim its working set.
    /// </summary>
    private void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (IsVisible) return;
        Host.Children.Clear();
        _original = "";
        OnDismissed?.Invoke();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Never activate/steal focus, so Replace can paste into the source app.
        var h = new WindowInteropHelper(this).Handle;
        SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_NOACTIVATE);
    }

    // --- public API -------------------------------------------------------

    /// <summary>Warm up the layered window once at startup so the first real show is instant.</summary>
    public void Prewarm()
    {
        Left = -10000; Top = -10000;
        Show();
        Hide();
    }

    public void ShowLoading()
    {
        Host.Children.Clear();
        AddHeader(showRegen: false);
        var loading = new TextBlock
        {
            Text = "Thinking…  ✍️",
            FontSize = 12,
            Margin = new Thickness(0, 2, 0, 0),
        };
        loading.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        Host.Children.Add(loading);
        if (!IsVisible) Show();
        PlaceBottomRight();
    }

    public void ShowSuggestions(string original, Suggestions s, AppConfig cfg)
    {
        _original = original;
        Host.Children.Clear();
        AddHeader(showRegen: true);
        AddOriginal(original);
        bool translate = AiClient.LooksNonEnglish(original);  // label row 1 "Translation" vs "Correct grammar"
        foreach (var (key, _) in AiClient.VariantOrder)
        {
            if (!cfg.Variants.TryGetValue(key, out var on) || !on) continue;
            var text = s[key];
            if (string.IsNullOrWhiteSpace(text)) continue;
            Host.Children.Add(Separator());  // line above each section (incl. below the original)
            Host.Children.Add(BuildRow(AiClient.LabelFor(key, translate), text));
        }
        if (!IsVisible) Show();
        PlaceBottomRight();
    }

    public void ShowError(string message)
    {
        Host.Children.Clear();
        AddHeader(showRegen: true);
        var err = new TextBlock
        {
            Text = "⚠️  " + message,
            TextWrapping = TextWrapping.Wrap,
        };
        err.SetResourceReference(TextBlock.ForegroundProperty, "Text");
        Host.Children.Add(err);
        if (!IsVisible) Show();
        PlaceBottomRight();
    }

    // --- building blocks --------------------------------------------------
    /// <summary>Gentler wheel scrolling inside the small result boxes (default steps are too big here).</summary>
    private static void SlowWheel(object sender, MouseWheelEventArgs e)
    {
        var sv = (ScrollViewer)sender;
        sv.ScrollToVerticalOffset(sv.VerticalOffset - e.Delta / 6.0);
        e.Handled = true;
    }

    /// <summary>Briefly swap a button's label to a confirmation, then restore it.</summary>
    private static async void Flash(Button button, string original, string confirm)
    {
        button.Content = confirm;
        await Task.Delay(2000);
        // Only restore if it's still showing our confirmation (not re-clicked/rebuilt).
        if (Equals(button.Content, confirm)) button.Content = original;
    }

    private Border Separator()
    {
        // Bottom margin here (line → section header) is kept equal to the result box's
        // top margin (header → result box) so the buttons sit evenly between them.
        var line = new Border { Height = 1, Margin = new Thickness(0, 2, 0, 10) };
        line.SetResourceReference(Border.BackgroundProperty, "PopupBorder");
        return line;
    }

    private void AddHeader(bool showRegen)
    {
        var head = new Grid { Margin = new Thickness(0, 0, 0, 4) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock
        {
            Text = "QuickRevise",
            FontWeight = FontWeights.SemiBold,
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center,
        };
        title.SetResourceReference(TextBlock.ForegroundProperty, "Tag");
        Grid.SetColumn(title, 0);
        head.Children.Add(title);

        var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (showRegen)
        {
            var regen = new Button
            {
                Content = "Regenerate", ToolTip = "Regenerate",
                Padding = new Thickness(10, 3, 10, 3), FontSize = 11,
                Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            regen.Click += (_, _) => OnRegenerate?.Invoke();
            bar.Children.Add(regen);
        }
        bar.Children.Add(IconButton("✕", "Close", Hide));
        Grid.SetColumn(bar, 1);
        head.Children.Add(bar);

        Host.Children.Add(head);
    }

    private void AddOriginal(string original)
    {
        var snippet = original.Length <= 140 ? original : original[..137] + "…";
        var quote = new TextBlock
        {
            Text = $"“{snippet}”",
            FontStyle = FontStyles.Italic,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10),
        };
        quote.SetResourceReference(TextBlock.ForegroundProperty, "Muted");
        Host.Children.Add(quote);
    }

    private Button IconButton(string glyph, string tip, Action onClick)
    {
        var b = new Button
        {
            Content = glyph, ToolTip = tip, Style = (Style)FindResource("TitleBarButton"),
            Width = 26, Height = 22, FontSize = 14,
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    private UIElement BuildRow(string label, string text)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var tag = new TextBlock
        {
            Text = label,
            FontWeight = FontWeights.SemiBold, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
        };
        tag.SetResourceReference(TextBlock.ForegroundProperty, "Tag");
        Grid.SetColumn(tag, 0);
        head.Children.Add(tag);

        var btns = new StackPanel { Orientation = Orientation.Horizontal };
        var replace = new Button { Content = "Replace",
            Padding = new Thickness(11, 4, 11, 4), FontSize = 11, Margin = new Thickness(0, 0, 6, 0) };
        replace.Click += (_, _) => { OnReplace?.Invoke(text); Flash(replace, "Replace", "Replaced ✓"); };
        var copy = new Button { Content = "Copy", Padding = new Thickness(11, 4, 11, 4), FontSize = 11 };
        copy.Click += (_, _) => { Clipboard.SetText(text); Flash(copy, "Copy", "Copied ✓"); };
        btns.Children.Add(replace);
        btns.Children.Add(copy);
        Grid.SetColumn(btns, 1);
        head.Children.Add(btns);
        panel.Children.Add(head);

        var body = new TextBlock
        {
            Text = text,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 17,
            LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        };
        body.SetResourceReference(TextBlock.ForegroundProperty, "Text");

        // Cap at ~5 lines; longer results scroll instead of growing off-screen.
        var scroller = new ScrollViewer
        {
            MaxHeight = 5 * 17,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = body,
        };
        scroller.PreviewMouseWheel += SlowWheel;

        var box = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 10, 0, 0),  // header → box gap, matches Separator's bottom margin
            Child = scroller,
        };
        box.SetResourceReference(Border.BackgroundProperty, "SugBg");
        panel.Children.Add(box);
        return panel;
    }

    // --- positioning ------------------------------------------------------
    private void PlaceBottomRight()
    {
        UpdateLayout();  // so ActualHeight reflects the current content
        var wa = SystemParameters.WorkArea;
        const double margin = 16;
        Left = wa.Right - ActualWidth - margin;
        Top = wa.Bottom - ActualHeight - margin;
    }
}
