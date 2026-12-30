using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;
using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
partial class Shell
{
    readonly List<WebView2CompositionControl> tabs = new();
    readonly Border webHost = new();
    readonly Grid browserTabs = new() { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
    readonly StackPanel tabBar = new() { Orientation = Orientation.Horizontal };
    readonly ScrollViewer tabScroll = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    Button backButton = null!, forwardButton = null!, starButton = null!;
    const string HomeUrl = "https://www.roblox.com/";
    readonly TextBox urlBox = Box("", double.NaN, "Search or enter an address");
    readonly TextBlock webState = T("", 12, Dim);
    WebView2CompositionControl? tab;
    static bool Allowed(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
    void EnsureTab() { if (tabs.Count == 0) NewTab("https://www.roblox.com/"); }
    void Web(string url) { NewTab(url); Select(pages[5]); }
    void NavigationState()
    {
        backButton.IsEnabled = tab?.CanGoBack == true;
        forwardButton.IsEnabled = tab?.CanGoForward == true;
        bool saved = tab?.Source is Uri u && Read("links:" + universe, new List<string>()).Contains(u.AbsoluteUri);
        starButton.Content = Glyph(saved ? "\uE735" : "\uE734", 16, saved ? Mint : Ink);
        starButton.ToolTip = saved ? "Remove bookmark" : "Bookmark page";
    }
    void ActivateTab(WebView2CompositionControl v)
    {
        if (tiles.Count > 5) tiles[5].Face.Child = null;
        tab = v; webHost.Child = v;
        urlBox.Text = v.Source?.AbsoluteUri ?? "";
        webState.Text = "";
        ShowTabs(); NavigationState(); SyncHud();
    }
    readonly Stack<string> closedTabs = new();
    readonly List<string> visited = new();
    void Reopen() { if (closedTabs.TryPop(out string? url)) Web(url); else Notify("Browser", "No closed tabs"); }
    async void FindPage()
    {
        if (tab?.CoreWebView2 is not { } core) return;
        try { var opts = core.Environment.CreateFindOptions(); opts.SuppressDefaultFindDialog = false; opts.ShouldHighlightAllMatches = true; await core.Find.StartAsync(opts); }
        catch (Exception ex) { webState.Text = Error(ex); }
    }
    void BrowserHistory()
    {
        var menu = new ContextMenu();
        var restore = new MenuItem { Header = "Reopen closed tab", IsEnabled = closedTabs.Count > 0 };
        restore.Click += (_, _) => Reopen(); menu.Items.Add(restore); menu.Items.Add(new Separator());
        foreach (var url in visited)
        {
            var item = new MenuItem { Header = url.Length > 60 ? url[..60] + "…" : url }; item.Click += (_, _) => NewTab(url); menu.Items.Add(item);
        }
        var clear = new MenuItem { Header = "Clear session list" }; clear.Click += (_, _) => { visited.Clear(); closedTabs.Clear(); }; menu.Items.Add(clear);
        menu.IsOpen = true;
    }
    void CloseTab(WebView2CompositionControl v)
    {
        int i = tabs.IndexOf(v);
        if (i < 0) return;
        if (v.Source is Uri closed && Allowed(closed.AbsoluteUri)) closedTabs.Push(closed.AbsoluteUri);
        tabs.RemoveAt(i);
        if (v == tab)
        {
            if (tabs.Count > 0) ActivateTab(tabs[Math.Min(i, tabs.Count - 1)]);
            else
            {
                if (tiles.Count > 5) tiles[5].Face.Child = null; tab = null; webHost.Child = null; urlBox.Clear(); webState.Text = "";
                var pane = pages[5]; pane.Open = false; if (!FixedBrowserHud) pane.Pinned = false; SaveState(pane); SyncPins();
            }
        }
        v.Dispose(); ShowTabs();
    }
    void ShowTabs()
    {
        tabBar.Children.Clear();
        foreach (var v in tabs)
        {
            string title = v.CoreWebView2?.DocumentTitle ?? "";
            if (string.IsNullOrWhiteSpace(title)) title = v.Source?.Host ?? "New tab";
            var pick = Btn(title, () => ActivateTab(v));
            var label = T(title, 13, v == tab ? Ink : Dim, v == tab);
            label.TextWrapping = TextWrapping.NoWrap; label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.Margin = new(0); pick.Content = label; pick.ToolTip = title;
            pick.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            pick.Margin = new(0); pick.Padding = new(12, 0, 2, 0); pick.Background = Brushes.Transparent;
            var close = IconButton("\uE8BB", "Close tab", () => CloseTab(v), 11);
            var item = new Border
            {
                Child = Lanes((pick, 0), (close, -1)),
                Width = 172,
                Height = 34,
                CornerRadius = new(5),
                Margin = new(0, 0, 4, 0),
                Background = B(v == tab ? Raised : "Transparent"),
                BorderBrush = B(v == tab ? Mint : "Transparent"),
                BorderThickness = new(0, 0, 0, 2)
            };
            item.PreviewMouseDown += (_, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; CloseTab(v); } };
            tabBar.Children.Add(item);
            if (v == tab) item.Loaded += (_, _) => item.BringIntoView();
        }
    }
    async void NewTab(string url)
    {
        var v = new WebView2CompositionControl { CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = Path.Combine(Home, "WebView") } };
        tabs.Add(v); ActivateTab(v); urlBox.Text = url;
        try
        {
            await v.EnsureCoreWebView2Async(); if (!tabs.Contains(v)) return; var core = v.CoreWebView2; core.Settings.AreHostObjectsAllowed = false; core.Settings.IsWebMessageEnabled = false;
            ApplyPlayerBrowserSession(core);
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => { e.Cancel = true; webState.Text = "Open in an external browser to download"; };
            core.NewWindowRequested += (_, e) => { e.Handled = true; if (Allowed(e.Uri)) Dispatcher.InvokeAsync(() => NewTab(e.Uri)); };
            core.NavigationStarting += (_, e) => { if (!Allowed(e.Uri)) e.Cancel = true; };
            core.DocumentTitleChanged += (_, _) => { if (tabs.Contains(v)) ShowTabs(); };
            core.HistoryChanged += (_, _) => { if (tab == v) NavigationState(); };
            core.SourceChanged += (_, _) => { if (tab == v) { urlBox.Text = core.Source; NavigationState(); } };
            core.NavigationCompleted += (_, e) => { if (e.IsSuccess && Allowed(core.Source)) { visited.Remove(core.Source); visited.Insert(0, core.Source); if (visited.Count > 30) visited.RemoveAt(30); } if (tab == v) webState.Text = e.IsSuccess ? "" : e.WebErrorStatus.ToString(); };
            core.Navigate(url);
        }
        catch (Exception e) { if (tab == v) webState.Text = Error(e); }
    }
    FrameworkElement BrowserPage()
    {
        void Go()
        {
            string url = urlBox.Text.Trim(); if (url == "") return;
            if (!Allowed(url)) url = Allowed("https://" + url) && url.Contains('.') ? "https://" + url : "https://www.bing.com/search?q=" + Uri.EscapeDataString(url);
            if (tab?.CoreWebView2 is { } c) c.Navigate(url); else NewTab(url);
        }
        Enter(urlBox, Go);
        tabScroll.Content = tabBar;
        tabScroll.PreviewMouseWheel += (_, e) => { tabScroll.ScrollToHorizontalOffset(tabScroll.HorizontalOffset - e.Delta); e.Handled = true; };
        var add = IconButton("\uE710", "New tab", () => NewTab(HomeUrl));
        var all = IconButton("\uE70D", "All tabs", () =>
        {
            var list = new ContextMenu();
            foreach (var v in tabs)
            {
                var item = new MenuItem { Header = v.CoreWebView2?.DocumentTitle ?? "New tab", IsChecked = tab == v };
                item.Click += (_, _) => ActivateTab(v); list.Items.Add(item);
            }
            list.IsOpen = true;
        });
        browserTabs.Children.Add(Lanes((tabScroll, 0), (add, -1), (all, -1)));
        var marks = new ContextMenu();
        var menu = IconButton("\uE8FD", "Bookmarks", () =>
        {
            marks.Items.Clear(); string key = "links:" + universe; var list = Read(key, new List<string>());
            foreach (var u in list) { var item = new MenuItem { Header = u.Length > 65 ? u[..65] + "…" : u }; item.Click += (_, _) => NewTab(u); marks.Items.Add(item); }
            if (list.Count == 0) marks.Items.Add(new MenuItem { Header = "No bookmarks", IsEnabled = false }); marks.IsOpen = true;
        });
        backButton = IconButton("\uE72B", "Back", () => { if (tab?.CanGoBack == true) tab.GoBack(); });
        forwardButton = IconButton("\uE72A", "Forward", () => { if (tab?.CanGoForward == true) tab.GoForward(); });
        var reload = IconButton("\uE72C", "Reload", () => tab?.CoreWebView2?.Reload());
        starButton = IconButton("\uE734", "Bookmark page", () =>
        {
            if (tab?.Source?.AbsoluteUri is not string u || !Allowed(u)) return;
            string key = "links:" + universe; var list = Read(key, new List<string>());
            if (!list.Remove(u)) list.Add(u);
            Save(key, list); NavigationState();
        });
        var external = IconButton("\uE8A7", "Open in default browser", () => External(tab?.Source?.AbsoluteUri ?? ""));
        urlBox.Height = 32; urlBox.Padding = new(10, 3, 10, 3); urlBox.Margin = new(6, 0, 6, 0); urlBox.FontSize = 13;
        urlBox.GotKeyboardFocus += (_, _) => urlBox.SelectAll();
        var history = IconButton("\uE81C", "History", BrowserHistory);
        var nav = Lanes((backButton, -1), (forwardButton, -1), (reload, -1), (urlBox, 0), (starButton, -1), (menu, -1), (history, -1), (external, -1));
        nav.Margin = new(6, 4, 6, 6);
        webState.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Text.Length") { Source = webState, Converter = new NonEmpty() });
        webState.Margin = new(12, 0, 12, 6);
        return Top(EditOnly(Col(nav, webState)), webHost);
    }
    readonly TextBox original = Box(), translated = Box(), from = Box("en", 56), to = Box("ru", 56);
    readonly TextBlock translationState = T("", 13, Dim);
    bool consent, capturing;
    System.Drawing.Rectangle? lastArea;
    void Translate()
    {
        if (!consent) { translationState.Text = "Allow text sharing to translate online."; return; }
        var text = original.Text.Trim();
        if (text == "" || System.Text.Encoding.UTF8.GetByteCount(text) > 500) { translationState.Text = "Enter up to 500 bytes of text."; return; }
        if (!Regex.IsMatch(from.Text + ":" + to.Text, "^[a-z]{2}:[a-z]{2}$")) { translationState.Text = "Use two-letter language codes"; return; }
        Guard(translationState, async () =>
        {
            var r = await Api.Fetch("api.mymemory.translated.net/get?q=" + Uri.EscapeDataString(text) + "&langpair=" + from.Text + "%7C" + to.Text);
            if (r.S("responseStatus") != "200") throw new Exception(r.S("responseDetails"));
            translated.Text = System.Net.WebUtility.HtmlDecode(r.GetProperty("responseData").S("translatedText")); translationState.Text = "MyMemory       " + DateTime.Now.ToString("HH:mm");
        });
    }
    FrameworkElement TranslatePage()
    {
        foreach (var b in new[] { original, translated }) { b.Height = 108; b.TextWrapping = TextWrapping.Wrap; b.AcceptsReturn = true; b.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; }
        translated.IsReadOnly = true;
        return Scroll(Col(EditOnly(Col(Row(T("Language"), from, T("→"), to, Btn("Select area", () => Capture()), Btn("Retry", () => Capture(true))),
        original,
        Check("Allow sending text to MyMemory", false, v => consent = v),
        Row(Btn("Translate", Translate, true), Btn("Swap", () => { (from.Text, to.Text) = (to.Text, from.Text); original.Text = translated.Text; })))), translationState,
        T("Translation", 18, Violet, true), translated, EditOnly(Btn("Copy", () => { if (translated.Text.Length > 0) Clipboard.SetText(translated.Text); }))));
    }
    async void Capture(bool repeat = false)
    {
        if (capturing) return; capturing = true; bool prior = hidden;
        try
        {
            var region = Region(); hidden = true; Hide(); SyncPins(); await Task.Delay(150);
            System.Drawing.Rectangle? area = repeat ? lastArea : null;
            if (area == null)
            {
                var pick = new Window { WindowStyle = WindowStyle.None, AllowsTransparency = true, Topmost = true, ShowInTaskbar = false, Background = B("#44090815"), Cursor = Cursors.Cross, ResizeMode = ResizeMode.NoResize };
                var canvas = new Canvas(); pick.Content = canvas; var mark = new Border { BorderBrush = B(Mint), BorderThickness = new(2) }; canvas.Children.Add(mark);
                var h = new WindowInteropHelper(pick).EnsureHandle(); Native.SetWindowPos(h, 0, region.X, region.Y, region.R, region.B, 4);
                Point start = default; bool down = false;
                pick.MouseLeftButtonDown += (_, e) => { start = e.GetPosition(canvas); down = true; pick.CaptureMouse(); };
                pick.MouseMove += (_, e) => { if (!down) return; var r = new Rect(start, e.GetPosition(canvas)); Canvas.SetLeft(mark, r.Left); Canvas.SetTop(mark, r.Top); mark.Width = r.Width; mark.Height = r.Height; };
                pick.MouseLeftButtonUp += (_, e) =>
                {
                    if (!down) return; var r = new Rect(canvas.PointToScreen(start), canvas.PointToScreen(e.GetPosition(canvas)));
                    if (r.Width > 8 && r.Height > 8) area = new((int)r.X, (int)r.Y, (int)r.Width, (int)r.Height); pick.Close();
                };
                pick.KeyDown += (_, e) => { if (e.Key == Key.Escape) pick.Close(); };
                pick.ShowDialog(); await Task.Delay(120);
            }
            if (area is not { } a) return;
            var allowed = new System.Drawing.Rectangle(region.X, region.Y, region.R, region.B);
            a.Intersect(allowed); if (a.IsEmpty || a.Width < 5 || a.Height < 5) throw new Exception("Select the area again");
            lastArea = a;
            using var bitmap = new System.Drawing.Bitmap(a.Width, a.Height);
            using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(a.Location, System.Drawing.Point.Empty, a.Size);
            using var bytes = new MemoryStream(); bitmap.Save(bytes, System.Drawing.Imaging.ImageFormat.Png);
            using var stream = new InMemoryRandomAccessStream();
            using (var writer = new DataWriter(stream)) { writer.WriteBytes(bytes.ToArray()); await writer.StoreAsync(); writer.DetachStream(); }
            stream.Seek(0); var decoder = await BitmapDecoder.CreateAsync(stream);
            using var pixels = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore);
            var engine = OcrEngine.AvailableRecognizerLanguages.Where(l => l.LanguageTag.StartsWith(from.Text, StringComparison.OrdinalIgnoreCase)).Select(OcrEngine.TryCreateFromLanguage).FirstOrDefault() ?? OcrEngine.TryCreateFromUserProfileLanguages();
            if (engine == null) throw new Exception("Install the Windows OCR language pack");
            original.Text = (await engine.RecognizeAsync(pixels)).Text; translated.Clear();
            if (original.Text.Length == 0) translationState.Text = "No text found"; else Translate();
        }
        catch (Exception e) { translationState.Text = Error(e); }
        finally { capturing = false; hidden = prior; Restore(); Select(pages[7]); }
    }
}

