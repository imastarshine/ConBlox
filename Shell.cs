using System.Windows.Controls.Primitives;
using System.Runtime.InteropServices;
partial class Shell : Window
{
    readonly List<Pane> pages = new();
    readonly Canvas surface = new() { ClipToBounds = true };
    readonly Border strip;
    readonly Grid stage = new(), chrome = new();
    readonly StackPanel dock = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock state = T("", 12, Dim), hot = T("", 13, Dim), clock = T("", 18, Ink, true), titleText = T("", 17, Ink, true), timeText = T("", 13, Dim);
    readonly System.Windows.Forms.NotifyIcon tray = new() { Text = "ConBlox " + Program.Version, Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application, Visible = true };
    readonly string[] keys = { "Ctrl + Shift + Space", "Ctrl + Shift + F2", "Ctrl + Shift + F6" };
    readonly List<FrameworkElement> editingOnly = new();
    T EditOnly<T>(T node) where T : FrameworkElement { editingOnly.Add(node); return node; }
    long layoutId;
    double darkness = Math.Clamp(Read("shade", .64), .05, .95);
    bool quitting, hidden, testing, editing;
    nint target, previous;
    int tick, pid, z;
    DateTime started;
    PlayerLog log = new();
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint id);
    public Shell(bool test = false)
    {
        testing = test;
        Title = "ConBlox " + Program.Version;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false;
        Topmost = true; ShowActivated = false; Width = 1200; Height = 740;
        FontFamily = new("Segoe UI Variable Text, Segoe UI"); FontSize = 14; Foreground = B(Ink);
        UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Content = stage;
        stage.Children.Add(new Border { Child = accountView, Opacity = 0, IsHitTestVisible = false }); stage.Children.Add(hudBrowserParking); stage.Children.Add(wallpaper); stage.Children.Add(veil); stage.Children.Add(chrome); stage.Children.Add(surface);
        var dismiss = IconButton("\uE8BB", "Close overlay   Esc", Collapse);
        ((TextBlock)dismiss.Content).Foreground = Brushes.White;
        clock.Foreground = titleText.Foreground = Brushes.White; timeText.Foreground = Brushes.WhiteSmoke;
        var header = Top(Row(clock, IconButton("\uE721", "Commands   Ctrl+K", Palette), IconButton("\uEA8F", "Notifications", ShowInbox), dismiss), Col(titleText, timeText), Dock.Right);
        header.Margin = new(24, 14, 16, 0); header.VerticalAlignment = VerticalAlignment.Top;
        chrome.Children.Add(header);
        strip = new Border { Child = dock, Background = B("#202329"), BorderBrush = B("#32FFFFFF"), BorderThickness = new(1), CornerRadius = new(12), Padding = new(10, 7, 10, 7) };
        var fit = dockBox = new Viewbox { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new(12, 0, 12, 16), Child = strip };
        chrome.Children.Add(fit);
        stage.MouseLeftButtonDown += (_, e) => { if (!designing && e.OriginalSource == stage) Collapse(); };
        void Add(string name, string icon, FrameworkElement view)
        {
            var p = new Pane(name, view); pages.Add(p);
            if (pages.Count is 5 or 11) dock.Children.Add(new Border { Background = B("#36FFFFFF"), Width = 1, Height = 24, Margin = new(6, 0, 6, 0) });
            p.Nav = IconButton(icon, name, () =>
            {
                if (p.Open && Panel.GetZIndex(p.Frame) == z) { p.Open = false; Save(PosKey(p) + ":open", false); SyncPins(); }
                else Select(p);
            }, 21);
            p.Nav.Width = 38; p.Nav.Height = 36; p.Nav.Margin = new(2, 0, 2, 0);
            dock.Children.Add(p.Nav); CreatePanel(p);
        }
        Add("Game", "\uE7FC", Overview()); Add("Servers", "\uE968", Servers()); Add("Badges", "\uE735", Rewards()); Add("Profile", "\uE77B", Profile());
        Add("Performance", "\uE9D9", MonitorPage()); Add("Browser", "\uE774", BrowserPage()); Add("Notes", "\uE70B", Notes());
        Add("Translator", "\uE8C1", TranslatePage()); Add("Speedrun", "\uE916", RunPage()); Add("Timers", "\uE823", TimersPage()); Add("Friends", "\uE716", FriendsPage());
        Add("Game guides", "\uE82D", GuidesPage()); Add("Music", "\uE8D6", MusicPage());
        Add("Roblox settings", "\uE90F", Editor()); Add("Overlay", "\uE713", Settings());
        BuildHud(); ConfigureDock(); BuildCommands(); SizeChanged += (_, _) => { ArrangePanels(); LayoutHud(); if (propertiesTarget != null) Dispatcher.InvokeAsync(ReserveHudBar); };
        PreviewKeyDown += ShellKeys;
        tray.DoubleClick += (_, _) => Restore();
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Edit HUD", null, (_, _) => OpenHud(null));
        menu.Items.Add("Open overlay", null, (_, _) => Restore());
        menu.Items.Add("Roblox settings", null, (_, _) => { Restore(); Select(pages[^2]); });
        menu.Items.Add("Overlay settings", null, (_, _) => { Restore(); Select(pages[^1]); });
        updatesMenu = (System.Windows.Forms.ToolStripMenuItem)menu.Items.Add("Updates…", null, (_, _) => ShowUpdates());
        menu.Items.Add("Quit", null, (_, _) => ExitApp()); tray.ContextMenuStrip = menu;
        Closing += (_, e) => { if (!quitting) { e.Cancel = true; Collapse(); } };
        SourceInitialized += (_, _) => { var handle = Native.Handle(this); Native.SetWindowLongW(handle, -20, (Native.GetWindowLongW(handle, -20) | 0x80) & ~0x40000); HwndSource.FromHwnd(handle)!.AddHook(Hook); if (!testing) Bind(); };
        Deactivated += (_, _) => Dispatcher.InvokeAsync(() =>
        {
            if (!editing || testing || capturing || quitting) return;
            var fg = Native.GetForegroundWindow(); GetWindowThreadProcessId(fg, out uint proc);
            if (fg != 0 && proc != Environment.ProcessId) Dismiss(false);
        }, DispatcherPriority.Background);
    }
    Button IconButton(string glyph, string label, Action action, double size = 15)
    {
        var b = Symbol(glyph, label, action); b.Content = Glyph(glyph, size, Ink); b.Width = 32; b.Height = 32; b.Padding = new(0); b.Margin = new(1, 0, 1, 0);
        b.MinWidth = 0; b.MinHeight = 0; b.Background = Brushes.Transparent; ToolTipService.SetInitialShowDelay(b, 160);
        return b;
    }
    public void StartOverlay()
    {
        new WindowInteropHelper(this).EnsureHandle();
        LoadLayout();
        if (testing) return;
        if (pages[5].Pinned) EnsureBrowserHud(); Poll();
        ApiData.Schedule("friends", TimeSpan.FromSeconds(30), () => allowSync && signedId > 0 &&
            (Read("notify:Friends", true) && (Read("friendNotify:games", true) || Read("friendNotify:online", true)) || pages[10].Pinned || pages[10].View.IsVisible), () => RefreshFriends());
        ApiData.Schedule("account", TimeSpan.FromSeconds(30), () => allowSync && usePlayerSession && signedId == 0 && !connecting, ConnectAccount);
        ApiData.Schedule("badges", TimeSpan.FromMinutes(5), () => universe > 0 && (pages[2].Pinned || pages[2].View.IsVisible), () => syncAwards?.Invoke());
        ApiData.Schedule("game", TimeSpan.FromMinutes(1), () => place > 0 && (pid != 0 || pages[0].Pinned || pages[0].View.IsVisible), RefreshGame);
        Timer(80, Poll); Timer(1000, Second); Timer(250, RefreshHudText); StartAccount(); StartUpdates();
    }
    void CreatePanel(Pane p)
    {
        var close = IconButton("\uE8BB", "Close", () => { p.Open = false; SaveState(p); SyncPins(); });
        p.Pin = IconButton("\uE718", "Pin in game", () => { if (p.Pinned) Toggle(p); else OpenHud(p); });
        if (pages.Count > HudCount) p.Pin.Visibility = Visibility.Collapsed;
        var drag = new Thumb { Cursor = Cursors.SizeAll, Opacity = 0 };
        var caption = T(p.Name, 16, Ink, true); caption.Margin = new(12, 0, 0, 0); caption.TextWrapping = TextWrapping.NoWrap; caption.TextTrimming = TextTrimming.CharacterEllipsis;
        var title = new Grid(); title.Children.Add(caption); title.Children.Add(drag);
        var controls = Row(p.Pin, close); controls.Margin = new(0, 0, 4, 0); controls.VerticalAlignment = VerticalAlignment.Center;
        if (pages.Count <= HudCount) controls.Children.Insert(0, IconButton("\uE70F", "Edit game HUD", () => { OpenHud(p); HudProperties(tiles[pages.IndexOf(p)]); }));
        var head = p.Handle = new Border { Height = 38, Child = Top(controls, title, Dock.Right), BorderBrush = B("#20FFFFFF"), BorderThickness = new(0, 0, 0, 1) };
        bool browser = p.Name == "Browser";
        if (browser)
        {
            head.Height = 44;
            caption.Visibility = Visibility.Collapsed;
            title.Children.Add(browserTabs);
            browserTabs.Margin = new(8, 0, 38, 0);
            controls.Margin = new(0, 0, 6, 0);
            var maximize = IconButton("\uE740", "Maximize or restore", () => { p.Maximized = !p.Maximized; ArrangePanel(p); });
            controls.Children.Insert(controls.Children.Count - 1, maximize);
        }
        var inside = new Grid(); var holder = p.Holder = new Border { Padding = browser ? new(0) : new(12, 10, 12, 12), Child = p.View }; inside.Children.Add(Top(head, holder));
        var grip = p.Gripper = new Grid(); inside.Children.Add(grip);
        p.Frame = new Border { Background = B(tones[panelTone]), CornerRadius = browser ? new(9, 9, 0, 0) : new(9), BorderThickness = new(1), BorderBrush = B("#33FFFFFF"), Child = inside, Visibility = Visibility.Collapsed, ClipToBounds = true };
        surface.Children.Add(p.Frame);
        p.Frame.PreviewMouseDown += (_, _) => Raise(p);
        drag.DragDelta += (_, e) =>
        {
            if (p.Maximized) return;
            p.Pos = p.Pos with
            {
                X = Math.Clamp((Canvas.GetLeft(p.Frame) + e.HorizontalChange) / Math.Max(1, ActualWidth), 0, 1),
                Y = Math.Clamp((Canvas.GetTop(p.Frame) + e.VerticalChange) / Math.Max(1, ActualHeight), 0, 1)
            };
            ArrangePanel(p);
        };
        drag.MouseDoubleClick += (_, _) => { p.Maximized = !p.Maximized; ArrangePanel(p); };
        ResizeEdges((Grid)grip, p.Frame, () => !p.Maximized, (x, y, w, h) =>
        {
            p.Pos = p.Pos with { X = x / ActualWidth, Y = y / ActualHeight, W = w, H = h }; ArrangePanel(p);
        }, () => Save(PosKey(p), p.Pos), p.Name switch { "Browser" => 436, "Game guides" => 405, "Music" => 306, _ => 265 },
            p.Name switch { "Game guides" => 286, "Music" => 214, _ => 142 });
        drag.DragCompleted += (_, _) =>
        {
            if (!p.Maximized) { p.Pos = p.Pos with { X = Canvas.GetLeft(p.Frame) / Math.Max(1, ActualWidth), Y = Canvas.GetTop(p.Frame) / Math.Max(1, ActualHeight) }; Save(PosKey(p), p.Pos); }
        };
    }
    void ArrangePanels() { foreach (var p in pages) ArrangePanel(p); }
    void ArrangePanel(Pane p)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        double top = editing && h > 320 ? 70 : 0, bottom = editing ? 96 : 0;
        var area = Math.Max(1, h - top - bottom);
        double width = Math.Min(w - 16, p.Maximized ? w - 24 : p == pages[5] ? Math.Max(436, p.Pos.W) : p.Pos.W), height = Math.Min(area, p.Maximized ? area : p.Pos.H);
        p.Frame.Width = Math.Max(1, width); p.Frame.MaxHeight = Math.Max(1, height);
        p.Frame.Height = p.Frame.MaxHeight;
        Canvas.SetLeft(p.Frame, p.Maximized ? 12 : Math.Clamp(w * p.Pos.X, 8, Math.Max(8, w - width - 8)));
        Canvas.SetTop(p.Frame, p.Maximized ? top : Math.Clamp(h * p.Pos.Y, top, Math.Max(top, h - bottom - height)));
    }

    const int GuidesIndex = 11, MusicIndex = 12, HudCount = MusicIndex + 1;
    // Persisted slots 10 and 11 belong to the two settings panes in older profiles.
    int Slot(Pane p) => p.Name switch
    {
        "Roblox settings" => 10, "Overlay" => 11, "Friends" => 12,
        "Game guides" => 13, "Music" => 14, _ => pages.IndexOf(p)
    };
    string PosKey(Pane p) => $"overlay:{layoutId}:{Slot(p)}";
    void SaveState(Pane p) { Save(PosKey(p) + ":pin", p.Pinned); Save(PosKey(p) + ":open", p.Open); }
    void LoadLayout()
    {

        for (int i = 0; i < pages.Count; i++)
        {
            var p = pages[i]; var k = PosKey(p);
            Layout initial = Slot(p) switch
            {
                0 => new(.025, .12, 510, 490, .96),
                3 => new(.22, .14, 558, 432, 1),
                4 => new(.018, .04, 390, 336, .92),
                5 => new(.14, .11, 900, 610, 1),
                6 => new(.62, .12, 430, 344, .95),
                8 => new(.67, .14, 370, 400, .95),
                9 => new(.28, .14, 515, 418, 1),
                12 => new(.6, .12, 430, 480, 1),
                10 => new(.2, .11, 814, 606, 1),
                11 => new(.32, .16, 590, 496, 1),
                13 => new(.08, .11, 540, 562, 1),
                14 => new(.6, .14, 428, 258, 1),
                _ => new(.18, .15, 680, 476, .96)
            };
            p.Pos = Read(k, initial); p.Maximized = false;
            p.Pinned = p.Nav.Visibility == Visibility.Visible && i < HudCount && Read(k + ":pin", false); p.Open = p.Nav.Visibility == Visibility.Visible && Read(k + ":open", false);
            if (p.Open) Raise(p);
        }
        LoadHud(); ArrangePanels(); SyncPins();
    }
    void Raise(Pane p) { if (Panel.GetZIndex(p.Frame) != z || z == 0) Panel.SetZIndex(p.Frame, ++z); }
    void Select(Pane p)
    {
        p.Open = true; Raise(p); SaveState(p); SyncPins();
        if (p == pages[5]) EnsureTab();
    }
    void Toggle(Pane p) { p.Pinned = !p.Pinned; p.Open = true; SaveState(p); SyncPins(); }
    Native.Rect Region()
    {
        if (target != 0 && Native.GetClientRect(target, out var r) && Native.ClientToScreen(target, ref r) && r.R > 0 && r.B > 0) return r;
        var a = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
        return new() { X = a.X, Y = a.Y, R = a.Width, B = a.Height };
    }

    void Shade()
    {
        stage.Background = Brushes.Transparent;
        wallpaper.Visibility = veil.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
        wallpaper.Opacity = imageOpacity;
        veil.Background = new SolidColorBrush(Color.FromArgb((byte)(255 * darkness), 6, 10, 16));
    }
    void Collapse() => Dismiss(true);
    bool leavingOverlay;
    void Dismiss(bool focus)
    {
        if (designing && focus && !ApplyProperties()) return;
        if (listening != null) { listening = null; Bind(); }
        leavingOverlay = true;
        try { if (designing) FinishHud(true); ClosePopup(); editing = false; }
        finally { leavingOverlay = false; }
        if (focus) { var dest = target != 0 ? target : previous; if (dest != 0 && Native.IsWindow(dest)) Native.SetForegroundWindow(dest); }
        SyncPins();
    }
    public void Restore()
    {
        if (capturing) return;
        if (!editing) previous = Native.GetForegroundWindow();
        editingTarget = target;
        editing = true; hidden = false; SyncPins(); Activate(); Native.SetForegroundWindow(Native.Handle(this));
        if (pages[5].Open) EnsureTab(); if (pages[5].Pinned) EnsureBrowserHud();
    }
    public void ExitApp()
    {
        StopMusic();
        SaveSession(); if (designing) FinishHud(true); quitting = true; updateCancellation.Cancel(); githubUpdates.Dispose(); toastCancellation?.Cancel(); notificationQueue.Clear(); notificationWindow.Close(); ResetAccount(); playerSession.Dispose(); gameSubscription?.Dispose(); SaveNotes(); metrics.Dispose(); accountView.Dispose(); tray.Dispose(); foreach (var v in BrowserViews()) v.Dispose(); Application.Current.Shutdown();
    }
    bool? lastEditing;
    nint editingTarget;
    void SyncPins(nint? foreground = null)
    {
        if (quitting || pages.Count < HudCount + 2 || Native.Handle(this) == 0) return;
        if (editing && editingTarget != 0 && !applying &&
           (target != editingTarget || !Native.IsWindow(target) || Native.IsIconic(target))) editing = false;
        if (!editing && designing) FinishHud(true); if (!editing) ClosePopup();
        if (lastEditing != editing)
        {
            lastEditing = editing; Shade();
            chrome.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            foreach (var element in editingOnly) element.Visibility = chrome.Visibility;
            refreshMonitor();
            var hwnd = Native.Handle(this);
            int style = Native.GetWindowLongW(hwnd, -20);
            Native.SetWindowLongW(hwnd, -20, editing ? style & ~0x08000020 : style | 0x08000020);
            ArrangePanels();
        }
        SyncHud();
        PositionNotification();
        var active = target != 0 && Native.IsWindow(target) && !Native.IsIconic(target) && (foreground ?? Native.GetForegroundWindow()) == target;
        bool show = !capturing && (editing || active && !hidden && pages.Any(p => p.Pinned));
        if (!show) { if (IsVisible) Hide(); return; }
        if (editing)
        {
            UpdateHeadline(); strip.Background = B(tones[panelTone]);
        }
        foreach (var p in pages)
        {
            p.Frame.Visibility = (editing && !designing && p.Open) ? Visibility.Visible : Visibility.Collapsed;
            p.Handle.Visibility = p.Gripper.Visibility = chrome.Visibility;

            p.Frame.Opacity = editing ? 1 : p.Pos.Alpha;
            p.Frame.Background = B(tones[panelTone]);
            p.Frame.BorderBrush = B(editing ? "#35FFFFFF" : "Transparent");
            p.Pin.Background = B(p.Pinned ? Selected : "Transparent"); p.Pin.ToolTip = p.Pinned ? "Unpin from HUD" : "Pin in game";
            p.Nav.Background = B(p.Open ? "#48495D70" : "Transparent");
            ((TextBlock)p.Nav.Content).Foreground = B(p.Open ? Mint : Ink);
            ((TextBlock)p.Pin.Content).Foreground = B(p.Pinned ? Mint : Ink);
        }
        if (!testing || target != 0)
        {
            var r = Region(); var hwnd = Native.Handle(this);
            Native.GetClientRect(hwnd, out var rect); Native.ClientToScreen(hwnd, ref rect);
            if (rect.X != r.X || rect.Y != r.Y || rect.R != r.R || rect.B != r.B)
                Native.SetWindowPos(hwnd, -1, r.X, r.Y, r.R, r.B, 0x10);
        }
        if (!IsVisible) Show();
    }
}




