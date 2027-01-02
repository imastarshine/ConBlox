using System.Windows.Controls.Primitives;
partial class Shell
{
    readonly Border popup = new() { Visibility = Visibility.Collapsed, Background = B("#202329"), BorderThickness = new(1), BorderBrush = B(Line), CornerRadius = new(8), Padding = new(14), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new(12) };
    Action? cancelPopup, syncNumbers;
    Tile? propertiesTarget;
    Func<bool>? validateProperties;
    readonly TranslateTransform popupOffset = new();
    readonly Dictionary<Tile, Point> popupPositions = new();
    void ReserveHudBar()
    {
        if (propertiesTarget == null) return;
        double reserved = Math.Max(65, hudBar.ActualHeight + 15);
        popup.Margin = hudBar.VerticalAlignment == VerticalAlignment.Top ? new(10, reserved, 10, 10) : new(10, 10, 10, reserved);
        popup.Width = Math.Min(490, Math.Max(1, stage.ActualWidth - 20));
        popupOffset.X = popupOffset.Y = 0;
        UpdateLayout();
        if (popupPositions.TryGetValue(propertiesTarget, out var pos)) MoveProperties(pos.X, pos.Y);
    }
    void MoveProperties(double x, double y)
    {
        var origin = popup.TranslatePoint(new Point(), stage);
        x = Math.Clamp(x, 0, Math.Max(0, stage.ActualWidth - popup.ActualWidth));
        y = Math.Clamp(y, popup.Margin.Top, Math.Max(popup.Margin.Top, stage.ActualHeight - popup.ActualHeight - popup.Margin.Bottom));
        popupOffset.X += x - origin.X; popupOffset.Y += y - origin.Y;
        if (propertiesTarget != null) popupPositions[propertiesTarget] = new(x, y);
    }
    bool ApplyProperties()
    {
        if (propertiesTarget == null) return true;
        return KeepProperties();
    }
    bool KeepProperties()
    {
        if (propertiesTarget == null) return true;
        if (validateProperties?.Invoke() == false) return false;
        cancelPopup = null; ClosePopup(); return true;
    }
    void ClosePopup()
    {
        if (popup.Visibility != Visibility.Visible) return;
        propertiesTarget = null; syncNumbers = null; validateProperties = null;
        var cancel = cancelPopup; cancelPopup = null; popup.Child = null; popup.Visibility = Visibility.Collapsed; popup.RenderTransform = Transform.Identity; popup.Margin = new(12); cancel?.Invoke();
    }
    void ShowPopup(string title, FrameworkElement content, double width = 465, Action? cancel = null)
    {
        if (!KeepProperties()) return; ClosePopup(); popup.HorizontalAlignment = HorizontalAlignment.Center; cancelPopup = cancel; popup.Width = width;
        var heading = new Grid(); heading.Children.Add(T(title, 16, Ink, true));
        if (cancel != null)
        {
            var drag = new Thumb { Background = Brushes.Transparent, Opacity = 0, Cursor = Cursors.SizeAll, ToolTip = "Drag panel" };
            drag.DragDelta += (_, e) => { var p = popup.TranslatePoint(new Point(), stage); MoveProperties(p.X + e.HorizontalChange, p.Y + e.VerticalChange); };
            heading.Children.Add(drag);
        }
        var bar = Top(IconButton("\uE8BB", cancel == null ? "Close" : "Keep changes and close", () => { if (ApplyProperties()) ClosePopup(); }), heading, Dock.Right); bar.Margin = new(0, 0, 0, 8);
        var scroll = Scroll(content); scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        popup.Child = Top(bar, scroll); popup.Visibility = Visibility.Visible;
    }
    static bool Hex(string value) => Regex.IsMatch(value, @"^#[0-9a-fA-F]{6}$");
    void HudProperties(Tile t)
    {
        if (propertiesTarget == t) return; if (!KeepProperties()) return; ClosePopup(); StoreUndo();
        var original = t.Spec;
        var template = Box(original.Text); template.AcceptsReturn = true; template.Height = 74; template.MaxLength = 1600; template.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; template.VerticalContentAlignment = VerticalAlignment.Top;
        var x = Box("", 75); var y = Box("", 75); var w = Box("", 75); var h = Box("", 75);
        var font = Box(original.Font.ToString(), 65); var pad = Box(original.Pad.ToString(), 65);
        var color = Box(original.Color, 104); var fill = Box(original.Fill, 104);
        var error = T("", 12, "#FFAF91"); error.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Text.Length") { Source = error, Converter = new NonEmpty() });
        void Paint() { PlaceTile(t); t.Label.Text = TileText(t.Spec.Text); }
        bool writing = false;
        void Numbers() { if (writing) return; writing = true; try { x.Text = Math.Round(Canvas.GetLeft(t.Host)).ToString(); y.Text = Math.Round(Canvas.GetTop(t.Host)).ToString(); w.Text = Math.Round(t.Spec.W).ToString(); h.Text = Math.Round(t.Spec.H).ToString(); } finally { writing = false; } }
        Numbers();
        bool Update()
        {
            if (writing) return true;
            if (!int.TryParse(x.Text, out int px) || !int.TryParse(y.Text, out int py) || !int.TryParse(w.Text, out int width) || !int.TryParse(h.Text, out int height) || width < 36 || height < 16 || width > 16384 || height > 16384 || !int.TryParse(font.Text, out int size) || size < 8 || size > 48 || !int.TryParse(pad.Text, out int inset) || inset < 0 || inset > 32 || !Hex(fill.Text) || !Hex(color.Text))
            {
                error.Text = "Minimum 36 × 16, font 8–48, padding 0–32, colors #RRGGBB"; return false;
            }
            error.Text = "";
            t.Spec = t.Spec with { Text = template.Text, Font = size, Pad = inset, Color = color.Text, Fill = fill.Text };
            writing = true;
            try { Position(t, px, py, width, height, false); Paint(); }
            finally { writing = false; }
            return true;
        }
        foreach (var box in new[] { template, x, y, w, h, font, pad, color, fill }) box.TextChanged += (_, _) => Update();
        var fields = new ContextMenu();
        foreach (var token in "fps ms low cpu gpu ram vram game online rating name time place clock friends onlineFriends badges remaining servers run split delta timer translation note guide tip song artist source playback".Split(' '))
        {
            var item = new MenuItem { Header = token }; item.Click += (_, _) => { template.SelectedText = "{" + token + "}"; template.CaretIndex = template.SelectionStart + template.SelectionLength; template.Focus(); }; fields.Items.Add(item);
        }
        void Fit()
        {
            if (!Update()) return;
            var copy = new TextBlock { Text = t.Label.Text, FontSize = t.Spec.Font, FontFamily = t.Label.FontFamily }; copy.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            h.Text = Math.Max(16, Math.Ceiling(copy.DesiredSize.Height) + 2 * t.Spec.Pad + 2 + (t.Spec.Plot ? 30 : 0)).ToString();
            var coverWidth = t.Page == pages[MusicIndex] && hudCover.Visibility == Visibility.Visible ? hudCover.Width + 10 : 0;
            w.Text = Math.Max(36, Math.Ceiling(copy.DesiredSize.Width + coverWidth) + 2 * t.Spec.Pad + 8).ToString();
        }
        var buttons = Row(Btn("Insert field", () => fields.IsOpen = true), Btn("Fit text", Fit));
        if (t.Page == pages[MusicIndex])
        {
            buttons.Children.Add(Btn("Compact", () => { template.Text = "{song}\n{artist} · {source}"; w.Text = "310"; h.Text = "60"; }));
            buttons.Children.Add(Btn("Full", () => { template.Text = t.Default.Text; w.Text = "332"; h.Text = "80"; }));
        }
        if (t.Page == pages[4])
        {
            void Preset(string text, int width, int height) { template.Text = text; w.Text = width.ToString(); h.Text = (height + (t.Spec.Plot ? 30 : 0)).ToString(); }
            buttons.Children.Add(Btn("Inline", () => Preset(t.Default.Text, 520, 26)));
            buttons.Children.Add(Btn("Compact", () => Preset("FPS  {fps}   {ms}\nCPU  {cpu}   GPU  {gpu}\nRAM  {ram}", 260, 72)));
            buttons.Children.Add(Btn("Debug", () => Preset(pattern.Text, 345, 265)));
        }
        var align = new ComboBox { ItemsSource = new[] { "Left", "Center", "Right" }, SelectedItem = original.Alignment, Width = 102, Margin = new(0, 4, 8, 4) };
        align.SelectionChanged += (_, _) => { t.Spec = t.Spec with { Alignment = align.SelectedItem.ToString()! }; Paint(); };
        var fonts = new ComboBox { ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).Order().ToArray(), Width = 176, Margin = new(0, 4, 8, 4), SelectedItem = original.Typeface != "" ? original.Typeface : original.Mono ? "Consolas" : "Segoe UI" };
        fonts.SelectionChanged += (_, _) => { if (fonts.SelectedItem is string name) { t.Spec = t.Spec with { Typeface = name }; Paint(); } };
        var textTools = Col(template, buttons, Row(T("Font"), font, T("Padding"), pad, T("Text"), color),
            Row(fonts, align, Check("Shadow", original.Shadow, v => { t.Spec = t.Spec with { Shadow = v }; Paint(); })));
        if (t.Page == pages[4])
        {
            var threshold = Box(original.WarnFps.ToString(), 65);
            threshold.TextChanged += (_, _) => { if (int.TryParse(threshold.Text, out int n) && n >= 0 && n <= 1000) t.Spec = t.Spec with { WarnFps = n }; };
            textTools.Children.Add(Row(T("Warn below FPS"), threshold, Check("Frame time graph", original.Plot, v =>
            {
                t.Spec = t.Spec with { Plot = v }; if (int.TryParse(h.Text, out int height)) h.Text = Math.Max(16, height + (v ? 30 : -30)).ToString(); Paint();
            })));
        }
        var browserTools = Col(); Func<bool>? applyBrowserPage = null;
        if (t.Page == pages[5])
        {
            textTools.Visibility = Visibility.Collapsed;
            var address = Box(original.Url ?? "", double.NaN, "HUD page URL"); address.MaxLength = 4096;
            bool ApplyPage()
            {
                if (!TryHudUrl(address.Text, out var url)) { error.Text = "Enter an HTTP or HTTPS page URL without a username or password."; return false; }
                error.Text = ""; t.Spec = t.Spec with { Url = url }; hudBrowserFailure = "";
                EnsureBrowserHud(); SyncHud(); return true;
            }
            applyBrowserPage = ApplyPage;
            Enter(address, ApplyPageButton);
            void ApplyPageButton() { if (Update()) { hudBrowserRequested = ""; ApplyPage(); } }
            browserTools.Children.Add(T("HUD page URL", 13, Ink, true)); browserTools.Children.Add(address);
            browserTools.Children.Add(Row(Btn("Open page", ApplyPageButton, true), Btn("Use current tab", () => { address.Text = tab?.Source is Uri current && Allowed(current.AbsoluteUri) ? current.AbsoluteUri : HomeUrl; ApplyPageButton(); })));
            browserTools.Children.Add(T("Saved with this HUD layout. Leave empty to follow the active browser tab. A fixed page stays independent of other tabs.", 12, Dim));
        }
        var body = Col(Row(T("X"), x, T("Y"), y, T("W"), w, T("H"), h), browserTools, textTools,
            Row(T("Fill"), fill, Check("Lock position", original.Locked, v => t.Spec = t.Spec with { Locked = v })),
            SliderRow("Background", original.Background, 0, 1, v => { t.Spec = t.Spec with { Background = v }; Paint(); }),
            SliderRow("Widget opacity", original.Alpha, .15, 1, v => { t.Spec = t.Spec with { Alpha = v }; Paint(); }),
            Row(Check("Snap to edges", snapping, v => { snapping = v; Save("snap", v); }), Btn("Bring to front", () => { t.Spec = t.Spec with { Layer = tiles.Max(s => s.Spec.Layer) + 1 }; Paint(); })), error,
            Row(Btn("Apply", () => ApplyProperties(), true), Btn("Cancel", ClosePopup), Btn("Reset", () => { cancelPopup = null; ClosePopup(); t.Spec = t.Default; Paint(); if (t.Page == pages[5]) SyncHud(); }), Btn("Remove from HUD", () => RemoveHudTile(t))));
        ShowPopup(t.Page.Name + " HUD", body, 490, () => { t.Spec = original; Paint(); if (t.Page == pages[5]) SyncHud(); });
        propertiesTarget = t; syncNumbers = Numbers; validateProperties = () => Update() && (applyBrowserPage?.Invoke() ?? true);
        popupOffset.X = popupOffset.Y = 0; popup.RenderTransform = popupOffset;
        popup.HorizontalAlignment = Canvas.GetLeft(t.Host) < ActualWidth / 2 ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        ReserveHudBar();
    }
}
