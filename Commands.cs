partial class Shell
{
    record Shortcut(uint Mod, int Key)
    {
        public override string ToString() => Key == 0 ? "Unassigned" : ((Mod & 2) > 0 ? "Ctrl + " : "") + ((Mod & 4) > 0 ? "Shift + " : "") + ((Mod & 1) > 0 ? "Alt + " : "") + ((Mod & 8) > 0 ? "Win + " : "") + KeyInterop.KeyFromVirtualKey(Key);
    }
    class Command(string name, Action action, Shortcut initial)
    {
        public string Name = name;
        public Action Run = action;
        public Shortcut Default = initial, Binding = Read("bind:" + name, initial);
        public Button KeyButton = Btn("", () => { });
        public bool GameOnly = Read("scope:" + name, false);
        public bool Registered;
    }
    readonly List<Command> commands = new();
    readonly StackPanel bindingRows = Col();
    readonly TextBlock keyStatus = T("", 13, Dim);
    readonly TextBlock runKeys = T("", 13, Dim);
    Command? listening;
    void BuildCommands()
    {
        notificationWindow.Content = toast; notificationWindow.FontFamily = FontFamily;
        notificationWindow.SourceInitialized += (_, _) =>
        {
            var handle = Native.Handle(notificationWindow);
            Native.SetWindowLongW(handle, -20, (Native.GetWindowLongW(handle, -20) | 0x080000A0) & ~0x40000);
        };
        stage.Children.Add(popup);
        void Add(string name, Action action, int vk = 0) => commands.Add(new(name, action, new(vk == 0 ? 0u : 6u, vk)));
        Add("Toggle overlay", () => { if (editing) Collapse(); else Restore(); }, new[] { 32, 113, 117 }[Math.Clamp(Read("key", 0), 0, 2)]);
        Add("Hide or show HUD", () => { hidden = !hidden; SyncPins(); }, 118);
        Add("Translate screen area", () => Capture(), 119);
        Add("Start / split", Split, 120); Add("Pause / resume run", PauseRun, 121);
        Add("Reset speedrun", ResetRun);
        Add("Music · Previous track", () => _ = MusicCommand(MediaKey.Previous));
        Add("Music · Play / pause", () => _ = MusicCommand(MediaKey.PlayPause));
        Add("Music · Next track", () => _ = MusicCommand(MediaKey.Next));
        Add("Edit HUD", () => OpenHud(null));
        Add("Notifications", () => { if (!editing) Restore(); ShowInbox(); });
        Add("Updates", ShowUpdates);
        Add("Command palette", () => { if (!editing) Restore(); Palette(); });
        Add("Reopen closed tab", () => { if (!editing) Restore(); Reopen(); });
        Add("Copy Place ID", () => { if (place > 0) Clipboard.SetText(place.ToString()); });
        Add("Session history", () => { if (!editing) Restore(); Sessions(); });
        foreach (var p in pages) Add("Open " + p.Name, () => { if (!editing) Restore(); if (designing) FinishHud(true); Select(p); });
        foreach (var cmd in commands)
        {
            cmd.KeyButton.Click += (_, _) =>
            {
                if (listening != null) listening.KeyButton.Content = listening.Binding.ToString();
                cmd.KeyButton.Focus(); listening = cmd; cmd.KeyButton.Content = "Press keys…"; keyStatus.Text = "Esc cancels. Backspace clears."; Unbind();
            };
            cmd.KeyButton.LostKeyboardFocus += (_, _) => { if (listening == cmd) { listening = null; keyStatus.Text = ""; Bind(); } };
            var scope = Check("", cmd.GameOnly, v => { cmd.GameOnly = v; Save("scope:" + cmd.Name, v); Bind(); }); scope.ToolTip = "Only while Roblox or the overlay is active";
            var row = Lanes((T(cmd.Name), 0), (cmd.KeyButton, 190), (scope, 44), (IconButton("\uE7A7", "Restore default", () => Assign(cmd, cmd.Default)), 36));
            row.Tag = cmd.Name; bindingRows.Children.Add(row);
        }
        DescribeKeys();
    }
    void Unbind() { for (int i = 0; i < commands.Count; i++) { Native.UnregisterHotKey(Native.Handle(this), i + 1); commands[i].Registered = false; } }
    bool gameFocus;
    bool HasGameFocus() => target != 0 && (Native.GetForegroundWindow() == target || editing);
    void Bind()
    {
        if (testing || listening != null) return;
        Unbind(); gameFocus = HasGameFocus();
        for (int i = 0; i < commands.Count; i++)
        {
            var cmd = commands[i]; var b = cmd.Binding;
            if (b.Key == 0 || cmd.GameOnly && !gameFocus) continue;
            cmd.Registered = Native.RegisterHotKey(Native.Handle(this), i + 1, 0x4000u | b.Mod, (uint)b.Key);
        }
        DescribeKeys();
    }
    void DescribeKeys()
    {
        foreach (var c in commands)
        {
            bool failed = !testing && !c.Registered && c.Binding.Key != 0 && (!c.GameOnly || gameFocus);
            c.KeyButton.Content = c.Binding.ToString(); c.KeyButton.Foreground = B(failed ? "#FFAA91" : Ink);
            c.KeyButton.ToolTip = failed ? "Shortcut unavailable" : c.Name;
        }
        hot.Text = commands[0].Binding.ToString();
        runKeys.Text = commands[3].Binding + "   Split       " + commands[4].Binding + "   Pause";
    }
    void Assign(Command c, Shortcut b)
    {
        listening = null; keyStatus.Text = "";
        if (b.Key != 0 && commands.Any(x => x != c && x.Binding == b)) { keyStatus.Text = "Already assigned to " + commands.First(x => x != c && x.Binding == b).Name; Bind(); return; }
        var old = c.Binding; c.Binding = b; Bind();
        if (!testing && b.Key != 0 && !c.Registered && (!c.GameOnly || gameFocus)) { c.Binding = old; Bind(); keyStatus.Text = "Windows could not register that shortcut."; return; }
        Save("bind:" + c.Name, b); DescribeKeys();
    }
    readonly TextBox shortcutFilter = Box("", 170, "Filter shortcuts");
    FrameworkElement KeySettings()
    {
        keyStatus.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Text.Length") { Source = keyStatus, Converter = new NonEmpty() }); bindingRows.Margin = new(0, 0, 10, 0);
        var filter = shortcutFilter; filter.TextChanged += (_, _) => { foreach (FrameworkElement r in bindingRows.Children) r.Visibility = r.Tag.ToString()!.Contains(filter.Text, StringComparison.OrdinalIgnoreCase) ? Visibility.Visible : Visibility.Collapsed; };
        return Col(Row(T("Search"), filter, Btn("Reset all", () => { listening = null; foreach (var c in commands) { c.Binding = c.Default; Save("bind:" + c.Name, c.Binding); } Bind(); })),
        keyStatus, Lanes((T("Action", 12, Dim), 0), (T("Shortcut", 12, Dim), 190), (T("Game only", 12, Dim), 80)), bindingRows);
    }
    nint Hook(nint h, int msg, nint w, nint l, ref bool handled)
    {
        if (msg != 0x312 || w < 1 || w > commands.Count || listening != null) return 0;
        var cmd = commands[(int)w - 1]; handled = true; if (!cmd.GameOnly || HasGameFocus()) cmd.Run(); return 0;
    }
    void ShellKeys(object sender, KeyEventArgs e) => DispatchKeys(e, Keyboard.Modifiers, Keyboard.FocusedElement);
    void DispatchKeys(KeyEventArgs e, ModifierKeys modifiers, IInputElement? focus)
    {
        var k = e.Key == Key.System ? e.SystemKey : e.Key;
        if (listening != null)
        {
            e.Handled = true;
            if (k == Key.Escape) { listening = null; keyStatus.Text = ""; Bind(); return; }
            if (k is Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LWin or Key.RWin) return;
            int vk = KeyInterop.VirtualKeyFromKey(k);
            uint mod = (uint)modifiers;
            if (k == Key.Back) { Assign(listening, new(0, 0)); return; }
            if (mod == 0 && (vk < 112 || vk > 135) || k == Key.K && mod == 2) { keyStatus.Text = "Use a modifier or F1–F24. Ctrl+K opens commands."; return; }
            Assign(listening, new(mod, vk)); return;
        }
        if (!editing) return;
        if (k == Key.Escape)
        {
            e.Handled = true;
            if (popup.IsVisible) { if (ApplyProperties()) ClosePopup(); } else if (cleanPreview) { cleanPreview = false; SyncHud(); } else if (designing) FinishHud(false); else Collapse();
            return;
        }
        if (k == Key.K && modifiers == ModifierKeys.Control) { e.Handled = true; Palette(); return; }
        if (popup.IsVisible) return;
        if (designing)
        {
            if (k == Key.Delete && modifiers == ModifierKeys.None && selected is { } removed && focus is not System.Windows.Controls.Primitives.TextBoxBase)
            { RemoveHudTile(removed); e.Handled = true; return; }
            if (modifiers == ModifierKeys.Control && k is Key.Z or Key.Y) { UndoHud(k == Key.Y); e.Handled = true; }
            if (selected is { } t && !t.Spec.Locked && k is Key.Left or Key.Right or Key.Up or Key.Down)
            {
                e.Handled = true; StoreUndo(); int d = modifiers == ModifierKeys.Shift ? 10 : 1;
                Position(t, Canvas.GetLeft(t.Host) + (k == Key.Left ? -d : k == Key.Right ? d : 0), Canvas.GetTop(t.Host) + (k == Key.Up ? -d : k == Key.Down ? d : 0), t.Host.Width, t.Host.Height, false);
            }
            return;
        }
        if (pages[5].Frame.IsVisible && Panel.GetZIndex(pages[5].Frame) == z && k == Key.T && modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { Reopen(); e.Handled = true; return; }
        if (pages[5].Frame.IsVisible && Panel.GetZIndex(pages[5].Frame) == z && modifiers == ModifierKeys.Control)
        {
            if (k == Key.L) { urlBox.Focus(); urlBox.SelectAll(); }
            else if (k == Key.W && tab != null) CloseTab(tab);
            else if (k == Key.T) NewTab(HomeUrl);
            else if (k == Key.F) FindPage();
            else if (k is Key.Add or Key.OemPlus or Key.Subtract or Key.OemMinus or Key.D0 && tab != null) tab.ZoomFactor = k == Key.D0 ? 1 : Math.Clamp(tab.ZoomFactor + (k is Key.Add or Key.OemPlus ? .1 : -.1), .3, 3);
            else return; e.Handled = true;
        }
    }
    void Palette()
    {
        var input = Box("", double.NaN, "Search commands"); var list = new ListBox { Height = 278, Background = Brushes.Transparent, BorderThickness = new(0) };
        void Search()
        {
            list.Items.Clear();
            foreach (var c in commands.Where(c => c.Name.Contains(input.Text.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                var item = new ListBoxItem { Content = Top(T(c.Binding.Key == 0 ? "" : c.Binding.ToString(), 12, Dim), T(c.Name), Dock.Right), Tag = c, HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new(10, 6, 10, 6) };
                item.PreviewMouseLeftButtonUp += (_, _) => { ClosePopup(); c.Run(); }; list.Items.Add(item);
            }
            list.SelectedIndex = list.Items.Count > 0 ? 0 : -1;
        }
        input.TextChanged += (_, _) => Search();
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && list.SelectedItem is ListBoxItem i) { e.Handled = true; ClosePopup(); ((Command)i.Tag).Run(); }
            else if (list.Items.Count > 0 && e.Key is Key.Up or Key.Down) { e.Handled = true; list.SelectedIndex = Math.Clamp(list.SelectedIndex + (e.Key == Key.Up ? -1 : 1), 0, list.Items.Count - 1); list.ScrollIntoView(list.SelectedItem); }
        };
        Search(); ShowPopup("Commands", Col(input, list), 510); input.Focus();
    }
    readonly Window notificationWindow = new()
    {
        Title = "ConBlox notification", Width = 320, SizeToContent = SizeToContent.Height,
        WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
        Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false,
        Topmost = true, IsHitTestVisible = false, UseLayoutRounding = true
    };
    readonly Border toast = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed, Background = B("#202329"), BorderThickness = new(1), BorderBrush = B("#36FFFFFF"), CornerRadius = new(4), Padding = new(12, 10, 12, 10) };
    static readonly string[] notificationCorners = { "Bottom right", "Bottom left", "Top right", "Top left" };
    void PositionNotification()
    {
        if (!notificationWindow.IsVisible) return;
        var area = target != 0 && Native.IsWindow(target) && !Native.IsIconic(target) && HasGameFocus()
            ? Region() : DesktopNotificationArea();
        var handle = Native.Handle(notificationWindow);
        if (!Native.GetClientRect(handle, out var size)) return;
        int corner = Array.IndexOf(notificationCorners, Read("notificationCorner", "Bottom right"));
        int gap = Math.Max(8, (int)Math.Round(16 * VisualTreeHelper.GetDpi(notificationWindow).DpiScaleX));
        int left = area.X + ((corner is 1 or 3) ? gap : Math.Max(gap, area.R - size.R - gap));
        int top = area.Y + ((corner is 2 or 3) ? gap : Math.Max(gap, area.B - size.B - gap));
        Native.SetWindowPos(handle, -1, left, top, 0, 0, 0x11); // No resize or activation.
    }
    Native.Rect DesktopNotificationArea()
    {
        var screen = target != 0 && Native.IsWindow(target) ? System.Windows.Forms.Screen.FromHandle(target) : System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position);
        var area = screen.WorkingArea;
        return new() { X = area.X, Y = area.Y, R = area.Width, B = area.Height };
    }
    sealed record Notification(string Category, string Text, string Title, long FriendId);
    readonly List<string> messages = new();
    readonly Queue<Notification> notificationQueue = new();
    System.Threading.CancellationTokenSource? toastCancellation;
    string activeToastCategory = "";
    Notification? activeNotification;
    bool showingNotifications;
    void DrawNotification(Notification item)
    {
        var title = T(item.Title, 13, Ink, true); var detail = T(item.Text, 12, Dim);
        foreach (var line in new[] { title, detail })
        {
            line.Margin = new(0, 2, 0, 2); line.TextWrapping = TextWrapping.NoWrap; line.TextTrimming = TextTrimming.CharacterEllipsis;
        }
        var content = Col(title, detail);
        toast.Child = item.Category == "Friends" ? Lanes((FriendAvatar(item.FriendId, 38), -1), (content, 0)) : content;
    }
    void Notify(string category, string text, string? title = null, long friendId = 0)
    {
        if (quitting || !Read("notify:" + category, true)) return;
        messages.Insert(0, $"{DateTime.Now:HH:mm}   {category}   " + (title == null ? "" : title + " · ") + text);
        if (messages.Count > 50) messages.RemoveAt(50);
        if (notificationQueue.Count >= 30) notificationQueue.Dequeue();
        notificationQueue.Enqueue(new(category, text, title ?? category, friendId));
        ShowNextNotification();
    }
    async void ShowNextNotification()
    {
        if (showingNotifications) return;
        showingNotifications = true;
        try
        {
            while (!quitting && notificationQueue.TryDequeue(out var item))
            {
                if (!Read("notify:" + item.Category, true)) continue;
                activeToastCategory = item.Category;
                activeNotification = item;
                using var cancellation = new System.Threading.CancellationTokenSource(); toastCancellation = cancellation;
                DrawNotification(item);
                toast.Visibility = Visibility.Visible;
                notificationWindow.Show(); notificationWindow.UpdateLayout(); PositionNotification();
                toast.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(180)));
                try { await Task.Delay(item.Category == "Friends" ? 5500 : 4000, cancellation.Token); }
                catch (OperationCanceledException) { }
                toastCancellation = null; toast.Visibility = Visibility.Collapsed;
                if (!quitting) notificationWindow.Hide();
                activeToastCategory = ""; activeNotification = null;
            }
        }
        finally { showingNotifications = false; }
    }
    void ClearFriendNotifications()
    {
        var keep = notificationQueue.Where(n => n.Category != "Friends").ToArray(); notificationQueue.Clear();
        foreach (var item in keep) notificationQueue.Enqueue(item);
        messages.RemoveAll(m => m.Contains("   Friends   "));
        if (activeToastCategory == "Friends") toastCancellation?.Cancel();
    }
    void ShowInbox()
    {
        var list = Col(); foreach (var m in messages) list.Children.Add(T(m)); if (messages.Count == 0) list.Children.Add(T("No notifications", 14, Dim));
        var settings = Row(); foreach (var kind in new[] { "Timer", "Game", "Speedrun", "Badges", "Friends", "Updates" }) settings.Children.Add(Check(kind, Read("notify:" + kind, true), v => Save("notify:" + kind, v)));
        var corner = new ComboBox { ItemsSource = notificationCorners, SelectedIndex = Math.Max(0, Array.IndexOf(notificationCorners, Read("notificationCorner", "Bottom right"))), Width = 145, Margin = new(8, 3, 0, 3) };
        corner.SelectionChanged += (_, _) => { Save("notificationCorner", notificationCorners[corner.SelectedIndex]); PositionNotification(); };
        ShowPopup("Notifications", Col(settings, Row(T("Popup position", 12, Dim), corner), Rule(), new ScrollViewer { Content = list, MaxHeight = 340 }, Btn("Clear", () => { messages.Clear(); notificationQueue.Clear(); toastCancellation?.Cancel(); ClosePopup(); })), 540);
    }
}
