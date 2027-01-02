using System.Windows.Controls.Primitives;

partial class Shell
{
    record HudSpec(double X, double Y, double W, double H, string Text, int Font = 14, int Pad = 4, double Background = .75, string Color = "#FFFFFF", bool Locked = false, int Layer = 0, bool Mono = true, bool Shadow = false, string Fill = "#101010", double Alpha = 1, string Alignment = "Left", int WarnFps = 0, bool Plot = false, string Typeface = "", string Url = "");
    sealed class Tile(Pane p, HudSpec initial)
    {
        public Pane Page = p;
        public HudSpec Default = initial, Spec = initial;
        public Grid Host = new() { Focusable = true };
        public Border Face = new() { ClipToBounds = true, CornerRadius = new(3) };
        public TextBlock Label = new() { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        public System.Windows.Shapes.Polyline Line = new() { Stroke = B(Mint), StrokeThickness = 1.5, Height = 30, VerticalAlignment = VerticalAlignment.Bottom, ClipToBounds = true };
        public Grid Handles = new() { Background = Brushes.Transparent };
        public Border Outline = new() { BorderThickness = new(1), IsHitTestVisible = false };
    }
    readonly List<Tile> tiles = new();
    readonly Canvas hudLayer = new();
    readonly Border hudBar = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(6, 10, 6, 10), Background = B("#202329"), CornerRadius = new(8), Padding = new(8) };
    readonly TextBlock selectedLabel = T("", 14, Ink, true);
    Button? removeHudButton;
    bool designing, cleanPreview;
    bool snapping = Read("snap", true);
    Tile? selected;
    record Snapshot(HudSpec[] Values, bool[] Pins, int Selection);
    Snapshot? beforeEdit;
    readonly Stack<Snapshot> undoHud = new(), redoHud = new();
    Snapshot SnapshotNow() => new(tiles.Select(t => t.Spec).ToArray(), tiles.Select(t => t.Page.Pinned).ToArray(), selected == null ? -1 : tiles.IndexOf(selected));
    void StoreUndo() { undoHud.Push(SnapshotNow()); redoHud.Clear(); }
    void RestoreSnapshot(Snapshot s)
    {
        for (int i = 0; i < tiles.Count; i++) { tiles[i].Spec = s.Values[i]; tiles[i].Page.Pinned = s.Pins[i]; }
        Pick(s.Selection >= 0 && s.Selection < tiles.Count && tiles[s.Selection].Page.Pinned ? tiles[s.Selection] : tiles.FirstOrDefault(t => t.Page.Pinned)); LayoutHud(); SyncHud();
    }
    void UndoHud(bool forward)
    {
        if (!KeepProperties()) return; var from = forward ? redoHud : undoHud; var to = forward ? undoHud : redoHud;
        if (from.TryPop(out var s)) { to.Push(SnapshotNow()); RestoreSnapshot(s); }
    }
    static void ResizeEdges(Grid grid, FrameworkElement box, Func<bool> enabled, Action<double, double, double, double> change, Action save, double minW, double minH, Action? begin = null)
    {
        foreach (var (dx, dy) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1), (-1, -1), (1, -1), (-1, 1), (1, 1) })
        {
            bool corner = dx * dy != 0;
            var grip = new Thumb
            {
                Opacity = 0,
                Background = Brushes.Transparent,
                Width = dx == 0 ? double.NaN : corner ? 12 : 5,
                Height = dy == 0 ? double.NaN : corner ? 12 : 5,
                HorizontalAlignment = dx < 0 ? HorizontalAlignment.Left : dx > 0 ? HorizontalAlignment.Right : HorizontalAlignment.Stretch,
                VerticalAlignment = dy < 0 ? VerticalAlignment.Top : dy > 0 ? VerticalAlignment.Bottom : VerticalAlignment.Stretch,
                Cursor = dx == 0 ? Cursors.SizeNS : dy == 0 ? Cursors.SizeWE : dx == dy ? Cursors.SizeNWSE : Cursors.SizeNESW
            };
            grid.Children.Add(grip);
            double x = 0, y = 0, w = 0, h = 0; Point start = default;
            grip.DragStarted += (_, _) => { if (!enabled()) return; begin?.Invoke(); start = Mouse.GetPosition(box.Parent as IInputElement); x = Canvas.GetLeft(box); y = Canvas.GetTop(box); w = box.ActualWidth; h = box.ActualHeight; };
            grip.DragDelta += (_, _) =>
            {
                if (!enabled()) return;
                var parent = (FrameworkElement)box.Parent;
                var d = Mouse.GetPosition(parent) - start;
                double nw = Math.Clamp(w + d.X * dx, minW, Math.Max(minW, dx < 0 ? x + w : parent.ActualWidth - x));
                double nh = Math.Clamp(h + d.Y * dy, minH, Math.Max(minH, dy < 0 ? y + h : parent.ActualHeight - y));
                change(dx < 0 ? x + w - nw : x, dy < 0 ? y + h - nh : y, nw, nh);
            };
            grip.DragCompleted += (_, _) => { if (enabled()) save(); };
        }
    }
    void BuildHud()
    {
        stage.Children.Add(hudLayer); stage.Children.Add(hudBar);
        var defaults = new HudSpec[]{
            new(.01,.1,480,29,"{game}    {online} playing    {time}"),
            new(.01,.22,285,28,"Servers   {servers} loaded"),
            new(.99,.12,280,29,"Badges  {badges}    {remaining} left"),
            new(.99,.19,265,28,"@{name}    {friends} friends"),
            new(.01,.01,520,26,"{fps} FPS   {ms}   CPU {cpu}   GPU {gpu}   RAM {ram}",13,3),
            new(.99,.8,480,310,"",14,0,1),
            new(.01,.65,315,120,"{note}",15,7),
            new(.5,.8,510,80,"{translation}",16,6),
            new(.99,.01,285,48,"{run}\n{split}   {delta}",16,4),
            new(.99,.33,260,72,"{timer}"),
            new(.99,.25,270,28,"Friends  {friends}   {onlineFriends} online"),
            new(.01,.34,342,112,"{guide}\n{tip}",15,9,Mono:false),
            new(.01,.85,332,80,"{song}\n{artist}\n{source}  ·  {playback}",14,8,Mono:false)
        };
        for (int i = 0; i < defaults.Length; i++)
        {
            var t = new Tile(pages[i], defaults[i]); tiles.Add(t); hudLayer.Children.Add(t.Host);
            if (i != 5) t.Face.Child = i == 4 ? Top(t.Line, t.Label, Dock.Bottom) : t.Label;
            if (i == MusicIndex) BuildMusicHud(t);
            t.Host.Children.Add(t.Face); t.Host.Children.Add(t.Outline); t.Host.Children.Add(t.Handles);
            var move = new Thumb { Background = Brushes.Transparent, Opacity = 0, Cursor = Cursors.SizeAll }; t.Handles.Children.Add(move);
            t.Handles.PreviewMouseDown += (_, _) => Pick(t);
            t.Host.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (!designing || cleanPreview || e.ClickCount != 2) return;
                Pick(t); if (selected == t) HudProperties(t); e.Handled = true;
            };
            var menu = new ContextMenu();
            var edit = new MenuItem { Header = "Edit…", InputGestureText = "Double-click" }; edit.Click += (_, _) => { Pick(t); if (selected == t) HudProperties(t); };
            var remove = new MenuItem { Header = "Remove from HUD", InputGestureText = "Delete" }; remove.Click += (_, _) => RemoveHudTile(t);
            var locked = new MenuItem { Header = "Lock position", IsCheckable = true }; locked.Click += (_, _) => { StoreUndo(); t.Spec = t.Spec with { Locked = locked.IsChecked }; };
            var front = new MenuItem { Header = "Bring to front" }; front.Click += (_, _) => { StoreUndo(); t.Spec = t.Spec with { Layer = tiles.Max(v => v.Spec.Layer) + 1 }; PlaceTile(t); };
            menu.Items.Add(edit); menu.Items.Add(remove); menu.Items.Add(new Separator()); menu.Items.Add(locked); menu.Items.Add(front);
            t.Host.ContextMenu = menu;
            t.Host.ContextMenuOpening += (_, e) =>
            {
                if (!designing || cleanPreview || !t.Page.Pinned) { e.Handled = true; return; }
                Pick(t); if (selected != t) { e.Handled = true; return; } locked.IsChecked = t.Spec.Locked;
            };
            move.DragStarted += (_, _) => StoreUndo();
            move.DragDelta += (_, e) => { if (!t.Spec.Locked) Position(t, Canvas.GetLeft(t.Host) + e.HorizontalChange, Canvas.GetTop(t.Host) + e.VerticalChange, t.Host.Width, t.Host.Height, true); };
            ResizeEdges(t.Handles, t.Host, () => !t.Spec.Locked, (x, y, w, h) => Position(t, x, y, w, h, false), () => { }, 36, 16, StoreUndo);
        }
        removeHudButton = Btn("Remove", () => { if (selected != null) RemoveHudTile(selected); }); removeHudButton.IsEnabled = false; removeHudButton.ToolTip = "Remove selected widget from HUD · Delete · Ctrl+Z to undo";
        var buttons = Row(Btn("Widgets", ChooseTiles), IconButton("\uE8B7", "Layout profiles", LayoutProfiles), selectedLabel, Btn("Edit", () => { if (selected != null) HudProperties(selected); }), removeHudButton,
            IconButton("\uE7A7", "Undo", () => UndoHud(false)), IconButton("\uE7A6", "Redo", () => UndoHud(true)),
            IconButton("\uE74B", "Move toolbar", () => { hudBar.VerticalAlignment = hudBar.VerticalAlignment == VerticalAlignment.Top ? VerticalAlignment.Bottom : VerticalAlignment.Top; ReserveHudBar(); }),
            Btn("Preview", () => { if (!ApplyProperties()) return; cleanPreview = true; SyncHud(); }), Btn("Cancel", () => FinishHud(false)), Btn("Save to menu", () => { if (ApplyProperties()) FinishHud(true); }), Btn("Done  (Save & exit)", () => { if (ApplyProperties()) Collapse(); }, true));
        hudBar.Child = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, Child = buttons };
        hudBar.SizeChanged += (_, _) => { if (propertiesTarget != null) Dispatcher.InvokeAsync(ReserveHudBar); };
        foreach (var b in buttons.Children.OfType<Button>())
        {
            if (b.Content as string == "Done  (Save & exit)") b.ToolTip = "Save and exit to game";
            if (b.Content as string == "Cancel") b.ToolTip = "Discard changes and return to menu (Esc)";
        }
        stage.PreviewMouseDown += (_, e) => { if (designing && cleanPreview) { cleanPreview = false; SyncHud(); e.Handled = true; } };
        dock.Children.Insert(0, IconButton("\uE8A9", "HUD editor", () => OpenHud(null), 20));
        SyncHud();
    }
    void Pick(Tile? t)
    {
        if (propertiesTarget != null && propertiesTarget != t && !KeepProperties()) return;
        selected = t; selectedLabel.Text = t?.Page.Name ?? "Add a widget";
        if (removeHudButton != null) removeHudButton.IsEnabled = t != null;
        if (designing && !popup.IsVisible) t?.Host.Focus();
        foreach (var v in tiles) v.Outline.BorderBrush = B(v == t ? Mint : "#70FFFFFF");
    }
    void RemoveHudTile(Tile t)
    {
        if (!designing || !t.Page.Pinned) return;
        if (propertiesTarget == t) ClosePopup();
        else if (!ApplyProperties()) return;
        StoreUndo(); if (t.Host.ContextMenu != null) t.Host.ContextMenu.IsOpen = false;
        t.Page.Pinned = false; Pick(tiles.FirstOrDefault(v => v.Page.Pinned)); SyncHud();
    }
    void Position(Tile t, double x, double y, double w, double h, bool snap)
    {
        double maxX = Math.Max(0, ActualWidth - w), maxY = Math.Max(0, ActualHeight - h);
        double Axis(double a, double max)
        {
            if (max <= 0) return 0;
            if (snap && snapping && !Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
            {
                if (a < 8) a = 0; else if (a > max - 8) a = max; else if (Math.Abs(a - max / 2) < 5) a = max / 2;
            }
            return Math.Clamp(a / max, 0, 1);
        }
        t.Spec = t.Spec with { X = Axis(x, maxX), Y = Axis(y, maxY), W = w, H = h }; LayoutTile(t);
    }
    void LayoutTile(Tile t)
    {
        var s = t.Spec; var b = t.Host;
        b.Width = Math.Min(s.W, ActualWidth); b.Height = Math.Min(s.H, ActualHeight);
        Canvas.SetLeft(b, s.X * (ActualWidth - b.Width)); Canvas.SetTop(b, s.Y * (ActualHeight - b.Height));
        if (t == propertiesTarget) syncNumbers?.Invoke();
    }
    void PlaceTile(Tile t)
    {
        LayoutTile(t);
        var s = t.Spec; var b = t.Host;
        Panel.SetZIndex(b, s.Layer);
        t.Face.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s.Fill)) { Opacity = s.Background };
        t.Face.Opacity = s.Alpha; t.Face.Padding = new(s.Pad);
        t.Line.Visibility = s.Plot ? Visibility.Visible : Visibility.Collapsed;
        t.Label.TextAlignment = s.Alignment == "Right" ? TextAlignment.Right : s.Alignment == "Center" ? TextAlignment.Center : TextAlignment.Left;
        t.Label.Foreground = B(s.Color); t.Label.FontSize = s.Font; t.Label.FontFamily = s.Typeface != "" ? new(s.Typeface) : s.Mono ? new("Cascadia Mono, Consolas") : FontFamily;
        t.Label.Effect = s.Shadow ? new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 1 } : null;
        t.Label.TextWrapping = t.Page == pages[6] || t.Page == pages[7] || t.Page == pages[GuidesIndex] ? TextWrapping.Wrap : TextWrapping.NoWrap;
        if (t.Page == pages[MusicIndex]) SizeMusicCover(t);
    }
    void LayoutHud() { foreach (var t in tiles) PlaceTile(t); }
    string HudKey(Tile t, long id) => $"tile:{id}:{t.Page.Name}";
    void LoadHud()
    {
        if (designing) FinishHud(false);
        foreach (var t in tiles)
        {
            var fallback = t.Default;
            if (t.Page == pages[4] && Read("customHud", Get("pattern", "").Length > 0)) fallback = fallback with { Text = pattern.Text, H = 240, W = 340 };
            t.Spec = Read(HudKey(t, layoutId), Read(HudKey(t, 0), fallback));
            if (layoutId != 0 && Get(PosKey(t.Page) + ":pin") == "") t.Page.Pinned = Read($"overlay:0:{Slot(t.Page)}:pin", false);
        }
        if (pages[5].Pinned && !testing) EnsureBrowserHud(); LayoutHud(); RefreshHudText();
    }
    void OpenHud(Pane? pane)
    {
        if (!editing) Restore(); if (!KeepProperties()) return; ClosePopup();
        if (!designing) { beforeEdit = SnapshotNow(); undoHud.Clear(); redoHud.Clear(); }
        designing = true; cleanPreview = false; stage.Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0));
        if (pane != null) pane.Pinned = true;
        Pick(pane == null ? tiles.FirstOrDefault(t => t.Page.Pinned) : tiles.First(t => t.Page == pane));
        if (pages[5].Pinned) EnsureBrowserHud();
        LayoutHud(); RefreshHudText(); SyncPins();
    }
    void FinishHud(bool save)
    {
        if (!designing) return; if (save && !KeepProperties()) return; ClosePopup();
        if (save) WriteBatch(() =>
        {
            foreach (var t in tiles) { Save(HudKey(t, layoutId), t.Spec); Save(PosKey(t.Page) + ":pin", t.Page.Pinned); }
        });
        else if (beforeEdit != null) RestoreSnapshot(beforeEdit);
        designing = false; cleanPreview = false; Shade(); if (!leavingOverlay) SyncPins();
    }
    void SyncHud()
    {
        bool view = designing || !editing;
        hudLayer.Visibility = view ? Visibility.Visible : Visibility.Collapsed;
        hudBar.Visibility = designing && !cleanPreview ? Visibility.Visible : Visibility.Collapsed;
        chrome.Visibility = editing && !designing ? Visibility.Visible : Visibility.Collapsed;
        if (designing) veil.Visibility = wallpaper.Visibility = Visibility.Collapsed;
        foreach (var t in tiles)
        {
            t.Host.Visibility = view && t.Page.Pinned ? Visibility.Visible : Visibility.Collapsed;
            t.Handles.Visibility = t.Outline.Visibility = hudBar.Visibility;
            t.Face.IsHitTestVisible = false;
        }
        SyncBrowserHud(view);
    }
    void LayoutProfiles()
    {
        if (!ApplyProperties()) return;
        var menu = new ContextMenu();
        void Item(string title, Action action) { var item = new MenuItem { Header = title }; item.Click += (_, _) => action(); menu.Items.Add(item); }
        Item("Use global layout", () => { StoreUndo(); foreach (var t in tiles) { t.Spec = Read(HudKey(t, 0), t.Default); t.Page.Pinned = Read($"overlay:0:{Slot(t.Page)}:pin", false); } LayoutHud(); Pick(tiles.FirstOrDefault(t => t.Page.Pinned)); SyncHud(); });
        if (layoutId != 0) Item("Save as global default", () =>
        {
            if (MessageBox.Show("Replace the global layout with this layout?", "ConBlox", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
            foreach (var t in tiles) { Save(HudKey(t, 0), t.Spec); Save($"overlay:0:{Slot(t.Page)}:pin", t.Page.Pinned); }
        });
        Item("Reset positions and styles", () => { StoreUndo(); foreach (var t in tiles) t.Spec = t.Default with { Url = t.Spec.Url }; LayoutHud(); RefreshHudText(); });
        menu.IsOpen = true;
    }
    void ChooseTiles()
    {
        if (!ApplyProperties()) return;
        var menu = new ContextMenu();
        foreach (var t in tiles)
        {
            var item = new MenuItem { Header = t.Page.Name, IsChecked = t.Page.Pinned };
            item.Click += (_, _) => { StoreUndo(); t.Page.Pinned = !t.Page.Pinned; if (t.Page.Pinned && t.Page == pages[5]) EnsureBrowserHud(); Pick(t.Page.Pinned ? t : tiles.FirstOrDefault(v => v.Page.Pinned)); SyncHud(); };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }
    string remaining = "—", onlineFriends = "—";
    Func<string> timerSummary = () => "";
    string RunStage => stages.Length == 0 ? "Ready" : splits.Count == stages.Length ? "Finished" : race.IsRunning ? stages[splits.Count] : "Paused";
    string RunDelta => splits.Count > 0 && record.Length >= splits.Count ? $"{(splits[^1] - record[splits.Count - 1]) / 1000d:+0.000;-0.000;0} s" : "";
    string TileText(string format)
    {
        var result = Expand(format).Replace("{run}", Time(race.ElapsedMilliseconds)).Replace("{split}", RunStage).Replace("{delta}", RunDelta)
            .Replace("{remaining}", remaining).Replace("{onlineFriends}", onlineFriends).Replace("{servers}", servers.Count.ToString()).Replace("{timer}", timerSummary());
        if (result.Contains("{translation}")) result = result.Replace("{translation}", translated.Text);
        if (result.Contains("{note}")) result = result.Replace("{note}", new TextRange(note.Document.ContentStart, note.Document.ContentEnd).Text.TrimEnd());
        return LiveFields(result);
    }
    void RefreshHudText()
    {
        if (!testing) SyncMusic();
        foreach (var t in tiles) if (t.Page.Pinned || designing)
        {
            t.Label.Text = TileText(t.Spec.Text);
            if (t.Page != pages[4]) continue;
            t.Label.Foreground = B(t.Spec.WarnFps > 0 && int.TryParse(metrics.fps, out int fps) && fps < t.Spec.WarnFps ? "#FF896F" : t.Spec.Color);
            if (t.Spec.Plot)
            {
                var pts = new PointCollection(); int index = 100 - peaks.Count;
                foreach (double n in peaks) pts.Add(new Point(index++ * t.Line.ActualWidth / 99, 29 - Math.Min(n, 50) * .56));
                t.Line.Points = pts;
            }
        }
    }
}
