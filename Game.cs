partial class Shell
{
    long place, universe, root;
    int generation;
    IDisposable? gameSubscription;
    readonly TextBlock notice = T("", 13, Dim), gameTitle = T("Choose a game", 21, Ink, true), detail = T("", 14, Dim), session = T("Manual selection", 13, Mint);
    readonly TextBox gameInput = Box(Get("lastInput"), 288, "roblox.com/games/ link or Place ID");
    readonly System.Windows.Controls.Primitives.UniformGrid stats = new() { Columns = 3 };
    readonly StackPanel overviewInfo = Col(), welcome = Col();
    readonly TextBlock sub = T("", 14, Dim);
    FrameworkElement? gameLookup;
    readonly TextBlock placeLabel = T("", 12, Dim);
    void UpdateOverview()
    {
        if (gameLookup != null) gameLookup.Visibility = place == 0 ? Visibility.Visible : Visibility.Collapsed;
        ArrangePanels(); welcome.Visibility = place == 0 ? Visibility.Visible : Visibility.Collapsed;
        overviewInfo.Visibility = place > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    readonly StackPanel plot = Col();
    readonly Image cover = new() { Width = 95, Height = 95, Stretch = Stretch.UniformToFill, Margin = new(0, 0, 18, 0) };
    readonly Dictionary<string, FrameworkElement> gameFields = new();
    static readonly string[] GameLabels = { "Playing", "Visits", "Favorites", "Capacity", "Rating", "Likes / dislikes", "Chart", "Description" };
    T Configurable<T>(string label, T element) where T : FrameworkElement
    {
        gameFields[label] = element;
        element.Visibility = Read("field:" + label, true) ? Visibility.Visible : Visibility.Collapsed;
        return element;
    }
    int horizon = 60;
    double joinTime;
    bool refreshing;
    bool logs = Read("logs", false);
    readonly CheckBox detection = new();
    readonly TextBlock detectionState = T("", 13, Dim);
    void SetDetection(bool enabled)
    {
        if (logs != enabled) { logs = enabled; Save("logs", logs); log = new(); }
        detection.IsChecked = logs;
        detectionState.Text = !logs ? "" : pid == 0 ? "Waiting for Roblox" : "Waiting for a game";
    }
    FrameworkElement Overview()
    {
        void Open()
        {
            var m = Regex.Match(gameInput.Text.Trim(), @"^(?:https?://(?:www\.)?roblox\.com/(?:[\w-]+/)?games/)?(\d+)(?:[/?#].*)?$");
            if (!long.TryParse(m.Groups[1].Value, out var id) || id == 0) { notice.Text = "Enter a game link or numeric Place ID"; return; }
            Put("lastInput", id.ToString()); Switch(id, 0);
        }
        Enter(gameInput, Open);
        var title = Col(gameTitle, sub);
        var promo = Top(cover, title, Dock.Left); cover.Clip = new RectangleGeometry(new Rect(0, 0, 95, 95), 12, 12);
        var activeHero = Pad(promo, 10, "Transparent");
        var ranges = Row();
        void Period(int minutes)
        {
            horizon = minutes; ranges.Children.Clear();
            foreach (var (mins, s) in new[] { (60, "Hour"), (1440, "Day"), (10080, "Week") })
            {
                var b = Btn(s, () => Period(mins)); b.Background = B(mins == minutes ? Selected : "Transparent"); b.Foreground = B(mins == minutes ? Mint : Dim); b.Padding = new(10, 5, 10, 5); ranges.Children.Add(b);
            }
            Chart();
        }
        Period(60);
        var quick = Row(Btn("Find a server", () => Select(pages[1]), true), Btn("Badges", () => Select(pages[2])), Btn("Rolimon’s ↗", () => { if (root > 0) Web("https://www.rolimons.com/game/" + root); }), Symbol("\uE72C", "Refresh", RefreshGame));
        quick.Children.Insert(2, Btn("Guides", () => Select(pages[GuidesIndex])));
        overviewInfo.Children.Add(activeHero); overviewInfo.Children.Add(EditOnly(quick)); overviewInfo.Children.Add(Pad(stats, 6));
        var chartTitle = T("Players online", 17, Ink, true);
        var plotTop = Top(ranges, chartTitle, Dock.Right);
        overviewInfo.Children.Add(Configurable("Chart", Pad(Col(plotTop, plot))));
        overviewInfo.Children.Add(Configurable("Description", Pad(Col(T("About", 17, Ink, true), detail))));
        gameInput.Width = double.NaN; gameInput.Margin = new(0, 3, 8, 3);
        var prompt = T("Roblox game link or Place ID", 14, Dim); prompt.Margin = new(14, 0, 0, 0); prompt.IsHitTestVisible = false;
        void Hint() => prompt.Visibility = string.IsNullOrEmpty(gameInput.Text) && !gameInput.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
        gameInput.TextChanged += (_, _) => Hint(); gameInput.GotKeyboardFocus += (_, _) => Hint(); gameInput.LostKeyboardFocus += (_, _) => Hint(); Hint();
        var entry = new Grid(); entry.Children.Add(gameInput); entry.Children.Add(prompt);
        var open = Btn("Open", Open, true); open.Margin = new(0, 3, 0, 3); var lookup = Top(open, entry, Dock.Right);
        detection.Content = "Auto-detection";
        detection.ToolTip = "Read join and disconnect events from the current Roblox Player log";
        detection.Click += (_, _) => SetDetection(detection.IsChecked == true);
        SetDetection(logs);
        detectionState.Margin = new(16, 0, 0, 0);
        var detectRow = Lanes((detection, -1), (detectionState, 0));
        detectRow.Margin = new(0, 12, 0, 0);
        welcome.Children.Add(EditOnly(detectRow));
        gameLookup = lookup; overviewInfo.Children.Add(Row(placeLabel, IconButton("\uE8C8", "Copy place ID", () => Clipboard.SetText(place.ToString())))); quick.Children.Add(IconButton("\uE721", "Switch game", () => { lookup.Visibility = Visibility.Visible; gameInput.Focus(); gameInput.SelectAll(); }));
        var view = Col(lookup, EditOnly(notice), welcome, overviewInfo); notice.Margin = new(0, 0, 0, 0); notice.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Text.Length") { Source = notice, Converter = new NonEmpty() });
        view.SizeChanged += (_, _) =>
        {
            bool narrow = view.ActualWidth < 610;
            stats.Columns = view.ActualWidth < 380 ? 1 : narrow ? 2 : 3;
            chartTitle.Visibility = view.ActualWidth < 390 ? Visibility.Collapsed : Visibility.Visible;
            cover.Visibility = view.ActualWidth < 420 ? Visibility.Collapsed : Visibility.Visible;
        };
        view.Margin = new(0, 0, 12, 0);
        UpdateOverview(); return Scroll(view);
    }
    void Chart()
    {
        plot.Children.Clear(); var samples = History(universe, horizon);
        var box = new Canvas { Height = 90, ClipToBounds = true };
        void Draw()
        {
            box.Children.Clear(); long max = Math.Max(1, samples.Select(x => x.n).DefaultIfEmpty().Max());
            foreach (var s in samples)
            {
                double h = 2 + 84.0 * s.n / max;
                var rect = new System.Windows.Shapes.Rectangle { Width = Math.Max(2, box.ActualWidth / horizon), Height = h, Fill = B(Mint), ToolTip = $"{DateTimeOffset.FromUnixTimeSeconds(s.t * 60).ToLocalTime():g}   {s.n:N0}" };
                Canvas.SetLeft(rect, Math.Max(0, box.ActualWidth * (1 - (Minute - s.t + 1d) / horizon))); Canvas.SetBottom(rect, 0); box.Children.Add(rect);
            }
        }
        if (samples.Count == 1) plot.Children.Add(T("Collecting data…", 13, Dim));
        if (samples.Count > 1) { box.SizeChanged += (_, _) => Draw(); plot.Children.Add(box); }
        if (samples.Count != 1) plot.Children.Add(T(samples.Count == 0 ? "Select a game to see its chart" : $"Peak  {samples.Max(s => s.n):N0}        Samples: {samples.Count}", 12, Dim));
    }
    void Switch(long p, long u, double seconds = 0)
    {
        if (p == place && p != 0 && universe != 0 && (u == 0 || universe == u)) { joinTime = seconds; RefreshGame(); return; }
        SaveSession(); generation++; refreshing = false; place = p; root = 0; joinTime = seconds;
        SetUniverse(u); ClearServers(); gameName = gameTitle.Text = p == 0 ? "Choose a game" : "Loading game…"; detail.Text = ""; cover.Source = null; online = rating = "—"; stats.Children.Clear(); plot.Children.Clear(); notice.Text = "";
        MatchGuide(); UpdateOverview(); syncContext?.Invoke(); if (p != 0) RefreshGame();
    }
    void SetUniverse(long u)
    {
        if (universe == u) return;
        gameSubscription?.Dispose();
        gameSubscription = u > 0 ? Api.Subscribe($"games.roblox.com/v1/games?universeIds={u}", _ =>
        {
            if (!quitting && universe == u && !refreshing) Dispatcher.InvokeAsync(RefreshGame);
        }) : null; if (designing) FinishHud(true); SaveNotes(); universe = u; layoutId = u; LoadNotes(); var opened = pages.Where(p => p.Open).ToList(); LoadLayout(); if (editing) foreach (var p in opened) p.Open = true; ClearRewards();
    }
    async void RefreshGame()
    {
        if (refreshing || place == 0) return;
        refreshing = true; int gen = generation;
        try
        {
            notice.Text = "Loading…";
            if (universe == 0) { var id = await Api.Universe(place); if (gen != generation) return; if (id == 0) throw new Exception("Place ID not found"); SetUniverse(id); syncContext?.Invoke(); }
            var j = await Api.Game(universe); if (gen != generation) return;
            if (j.N("id") == 0) throw new Exception("Game unavailable");
            root = j.N("rootPlaceId"); MatchGuide(); gameName = gameTitle.Text = j.S("name"); online = j.N("playing").ToString("N0");
            Sample(universe, j.N("playing")); Chart();
            sub.Text = j.GetProperty("creator").S("name"); placeLabel.Text = "Place ID   " + place; detail.Text = $"Universe {universe}        Created {j.S("created").Split('T')[0]}        Updated {j.S("updated").Split('T')[0]}\n\n{j.S("description")}";
            stats.Children.Clear();
            void Stat(string label, string value) { var card = Pad(Col(T(label, 12, Dim), T(value, 18, label == "Playing" ? Mint : Ink, true)), 8, "Transparent"); card.Margin = new(0); stats.Children.Add(Configurable(label, card)); }
            Stat("Playing", online); Stat("Visits", j.N("visits").ToString("N0")); Stat("Favorites", j.N("favoritedCount").ToString("N0")); Stat("Capacity", j.S("maxPlayers"));
            notice.Text = ""; if (pid != 0 && sessionStart == null) { sessionStart = DateTime.Now; Notify("Game", gameName); }
            if (cover.Source == null) Picture(cover, $"games/icons?universeIds={universe}", gen);
            var votes = await Api.Fetch($"games.roblox.com/v1/games/{universe}/votes"); if (gen != generation) return;
            var up = votes.N("upVotes"); var down = votes.N("downVotes"); rating = up + down == 0 ? "—" : $"{100d * up / (up + down):F1}%"; Stat("Rating", rating); Stat("Likes / dislikes", $"{up:N0} / {down:N0}");
        }
        catch (Exception e) { if (gen == generation) { notice.Text = Error(e); if (root == 0) { gameTitle.Text = gameName = "No data"; if (gameLookup != null) gameLookup.Visibility = Visibility.Visible; } } }
        finally { if (gen == generation) refreshing = false; }
    }
    async void Picture(Image img, string query, int gen)
    {
        try
        {
            var data = await Api.Fetch("thumbnails.roblox.com/v1/" + query + "&size=150x150&format=Png&isCircular=false");
            if (gen >= 0 && gen != generation) return;
            var uri = new Uri(data.GetProperty("data")[0].S("imageUrl")); if (uri.Scheme == "https" && uri.Host.EndsWith(".rbxcdn.com")) img.Source = new System.Windows.Media.Imaging.BitmapImage(uri);
        }
        catch { }
    }
    void Poll()
    {
        tick++; if (gameFocus != HasGameFocus()) Bind();
        if (tick % 10 == 1)
        {
            try
            {
                using var player = Process.GetProcessesByName("RobloxPlayerBeta").FirstOrDefault(p => p.MainWindowHandle != 0);
                if ((player?.Id ?? 0) != pid)
                {
                    SaveSession(); target = player?.MainWindowHandle ?? 0; pid = player?.Id ?? 0; started = player?.StartTime ?? DateTime.Now; log = new();
                    metrics.Start(pid); if (!applying && logs && place != 0) Switch(0, 0);
                }
                if (player != null) target = player.MainWindowHandle;
                state.Text = pid == 0 ? "Waiting for Roblox" : "Roblox Player"; state.Foreground = B(pid == 0 ? Dim : Mint);
                if (logs && place == 0) SetDetection(true);
                if (!applying && logs && pid != 0 && log.Poll(started) is { } e) Switch(e.place, e.universe, e.load);
            }
            catch (Exception) { state.Text = "Log unavailable"; if (logs) detectionState.Text = state.Text; }
        }
        if (tick % 3 == 0 && (pages[4].Pinned || pages[4].View.IsVisible || editing)) RenderHud();
        SyncPins();
    }
    void Second()
    {
        if (pid != 0 && root > 0 && sessionStart == null) sessionStart = DateTime.Now;
        if (pages[4].Pinned || pages[4].View.IsVisible || editing) metrics.Computer();
        ApiData.Tick();
    }
}


