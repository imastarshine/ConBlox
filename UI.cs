global using System.Windows.Input;
static class UI
{
    public const string Ink = "#F6F7F9", Dim = "#B5BDCA", Mint = "#92CCFF", Violet = "#B3D8FF", Accent = Mint, Card = "#292E37", Back = "#15181E", Raised = "#363C46", Line = "#3C424C", Selected = "#263F58";
    static readonly Dictionary<string, SolidColorBrush> brushes = new();
    static readonly Windows.UI.ViewManagement.UISettings system = new();
    static bool light;
    static Color accent;
    public static Dictionary<string, string> Theme = Read("customTheme", new Dictionary<string, string>());
    public static void ApplyTheme(Dictionary<string, string> values)
    {
        Theme = values; Save("customTheme", values);
        foreach (var pair in brushes) if (!pair.Value.IsFrozen) pair.Value.Color = Resolve(pair.Key);
    }
    static Color Resolve(string key)
    {
        if (Theme.TryGetValue(key, out var hex) && Regex.IsMatch(hex, @"^#[0-9a-fA-F]{6}$")) return (Color)ColorConverter.ConvertFromString(hex);
        if (key == Mint || key == Violet) return accent;
        if (key == Selected)
        {
            double k = light ? .1 : .17; int baseColor = light ? 250 : 32;
            return Color.FromRgb((byte)(baseColor * (1 - k) + accent.R * k), (byte)(baseColor * (1 - k) + accent.G * k), (byte)(baseColor * (1 - k) + accent.B * k));
        }
        if (key == "#202329") return light ? Color.FromRgb(243, 243, 243) : Color.FromRgb(32, 32, 32);
        if (key == Raised && !light) return Color.FromRgb(54, 54, 54);
        if (key == Card && !light) return Color.FromRgb(43, 43, 43);
        if (key == Line && !light) return Color.FromRgb(59, 59, 59);
        if (key == "#151820" && !light) return Color.FromRgb(45, 45, 45);
        if (key == "#15191F" && !light) return Color.FromRgb(25, 25, 25);
        if (key == "#0C2420" && !light) return Color.FromRgb(10, 10, 10);

        if (light) key = key switch
        {
            Ink => "#181A1D",
            Dim => "#48505B",
            Card => "#FFFFFF",
            Back => "#F8F9FB",
            Raised => "#E6E9EE",
            Line => "#CFD3DB",
            Selected => "#D9DEE6",
            "#202329" => "#F4F4F4",
            "#26212E" => "#F7F1FB",
            "#171819" => "#E8E8E8",
            "#1B2531" => "#EAF1F9",
            "#151820" or "#13171E" or "#15191F" or "#0C1015" => "#FCFCFD",
            "#505661" => "#BFC3CA",
            "#0C2420" => "#FFFFFF",
            "#48495D70" => "#18000000",
            "#20FFFFFF" or "#35FFFFFF" or "#36FFFFFF" => "#22000000",
            "#FFAA91" or "#FFAF91" => "#A32B09",
            _ => key
        };
        return (Color)ColorConverter.ConvertFromString(key);
    }
    public static void FollowWindows()
    {
        void Refresh()
        {
            var foreground = system.GetColorValue(Windows.UI.ViewManagement.UIColorType.Foreground);
            light = foreground.G < 128;
            var color = system.GetColorValue(light ? Windows.UI.ViewManagement.UIColorType.AccentDark2 : Windows.UI.ViewManagement.UIColorType.AccentLight2);
            accent = Color.FromRgb(color.R, color.G, color.B);
            foreach (var pair in brushes) if (!pair.Value.IsFrozen) pair.Value.Color = Resolve(pair.Key);
            Application.Current.Resources["OverlayAccent"] = B(Mint); Application.Current.Resources["OverlayContrast"] = B("#0C2420");
        }
        Refresh();
        var dispatcher = Application.Current.Dispatcher;
        system.ColorValuesChanged += (_, _) => { if (!dispatcher.HasShutdownStarted) dispatcher.InvokeAsync(Refresh); };
    }
    public static Brush B(string hex)
    {
        if (!brushes.TryGetValue(hex, out var b)) { b = new SolidColorBrush(Resolve(hex)); brushes.Add(hex, b); }
        return b;
    }
    public static TextBlock T(string s = "", double size = 14, string color = Ink, bool bold = false) => new() { Text = s, Foreground = B(color), FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 3, 8, 3) };
    public static Button Btn(string s, Action click, bool primary = false)
    {
        var b = new Button { Content = s, Background = B(primary ? Accent : Raised), Foreground = B(primary ? "#0C2420" : Ink), FontWeight = FontWeights.Normal, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center, Padding = new(11, 6, 11, 6), Margin = new(0, 4, 8, 4), BorderThickness = new(0) }; string accessible = s switch { "↻" => "Refresh", "×" => "Close", "←" => "Back", "→" => "Forward", "☆" => "Toggle bookmark", "↗" => "Open externally", "+" => "Add", _ => s };
        if (accessible != s) b.ToolTip = accessible;
        System.Windows.Automation.AutomationProperties.SetName(b, accessible);
        b.Click += (_, _) => click(); return b;
    }
    public static TextBlock Glyph(string glyph, double size = 17, string color = Dim)
    {
        var icon = T(glyph, size, color); icon.FontFamily = new("Segoe Fluent Icons, Segoe MDL2 Assets"); icon.Margin = new(0); icon.HorizontalAlignment = HorizontalAlignment.Center; return icon;
    }
    public static Button Symbol(string glyph, string name, Action action)
    {
        var btn = Btn(name, action); btn.Content = Glyph(glyph, 16, Ink); btn.Padding = new(10); btn.ToolTip = name; return btn;
    }
    public static Border Rule() => new() { Height = 1, Background = B(Line), Margin = new(0, 8, 0, 8) };
    public static TextBlock Caption(string s) { var label = T(s, 12, Dim, true); label.Margin = new(0, 14, 0, 8); return label; }
    public static TextBox Box(string text = "", double w = double.NaN, string hint = "") { var box = new TextBox { Text = text, Width = w, Padding = new(10, 7, 10, 7), Margin = new(0, 4, 8, 4), VerticalContentAlignment = VerticalAlignment.Center, Background = B("#151820"), BorderBrush = B("#505661"), ToolTip = hint.Length > 0 ? hint : null }; if (hint.Length > 0) System.Windows.Automation.AutomationProperties.SetName(box, hint); return box; }
    public static Grid Lanes(params (UIElement element, double width)[] items)
    {
        var grid = new Grid();
        foreach (var (element, width) in items)
        {
            Grid.SetColumn(element, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width < 0 ? GridLength.Auto : width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
            grid.Children.Add(element);
        }
        return grid;
    }
    public static FrameworkElement Sections((string name, FrameworkElement body)[] tabs, int initial = 0, Action<int>? select = null)
    {
        var menu = Row(); var body = new Border { Margin = new(0, 16, 0, 0) };
        void Choose(int j)
        {
            body.Child = tabs[j].body;
            for (int i = 0; i < tabs.Length; i++)
            {
                var b = (Button)menu.Children[i];
                b.Foreground = B(i == j ? Ink : Dim);
                b.FontWeight = i == j ? FontWeights.SemiBold : FontWeights.Normal;
                b.BorderBrush = B(i == j ? Mint : "Transparent");
                b.Background = B(i == j ? Selected : "Transparent");
            }
            select?.Invoke(j);
        }
        for (int i = 0; i < tabs.Length; i++)
        {
            int j = i; var b = Btn(tabs[i].name, () => Choose(j)); b.BorderThickness = new(0, 0, 0, 2); b.Margin = new(0, 0, 6, 0);
            b.Padding = new(12, 7, 12, 7); menu.Children.Add(b);
        }
        Choose(Math.Clamp(initial, 0, tabs.Length - 1));
        return Top(menu, body);
    }
    public static CheckBox Check(string label, bool value, Action<bool> changed)
    {
        var c = new CheckBox { Content = label, IsChecked = value }; c.Click += (_, _) => changed(c.IsChecked == true); return c;
    }
    public static void Enter(TextBox b, Action action) => b.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; action(); } };
    public static StackPanel Col(params UIElement[] items) { var p = new StackPanel(); foreach (var i in items) p.Children.Add(i); return p; }
    public static WrapPanel Row(params UIElement[] items) { var p = new WrapPanel(); foreach (var i in items) p.Children.Add(i); return p; }
    public static DockPanel Top(UIElement top, UIElement body, Dock edge = Dock.Top) { var d = new DockPanel(); DockPanel.SetDock(top, edge); d.Children.Add(top); d.Children.Add(body); return d; }
    public static Border Pad(UIElement child, int n = 16, string color = Card) => new() { Background = B(color), CornerRadius = new(12), Padding = new(n), Child = child, Margin = new(0, 5, 0, 6) };
    public static ScrollViewer Scroll(UIElement c) => new() { Content = c };
    public static DispatcherTimer Timer(int ms, Action tick)
    {
        var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (_, _) => tick(); t.Start(); return t;
    }
    public static string Error(Exception e) => e switch { System.Net.Http.HttpRequestException h => "Network or API unavailable " + h.StatusCode, TaskCanceledException => "Request timed out", _ => e.Message };
    public static async void Guard(TextBlock status, Func<Task> work)
    {
        status.Text = "Loading…"; try { await work(); } catch (Exception e) { status.Text = Error(e); }
    }
    public static void External(string url) { if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https") Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); }
}
record Layout(double X, double Y, double W, double H, double Alpha);
class Pane(string name, FrameworkElement view)
{
    public readonly string Name = name;
    public readonly FrameworkElement View = view;
    public bool Open, Pinned, Maximized;
    public Border Holder = null!, Frame = null!, Handle = null!;
    public Button Nav = null!, Pin = null!;
    public FrameworkElement Gripper = null!;

    public Layout Pos = new(.03, .06, 440, 360, .94);
}
