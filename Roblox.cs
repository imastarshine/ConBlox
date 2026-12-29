partial class Shell
{
    Action? syncContext;
    FrameworkElement GameOnly(FrameworkElement real, string hint, string glyph, Action request)
    {
        var prompt = Col(Glyph(glyph, 34, Mint), Btn("Choose game", () => { Select(pages[0]); gameInput.Focus(); }, true));
        foreach (FrameworkElement child in prompt.Children) { child.HorizontalAlignment = HorizontalAlignment.Center; child.Margin = new(0, 8, 0, 8); }
        var intro = Pad(prompt, 24); intro.VerticalAlignment = VerticalAlignment.Top;
        var grid = new Grid(); grid.Children.Add(real); grid.Children.Add(intro);
        void Sync()
        {
            real.Visibility = place > 0 ? Visibility.Visible : Visibility.Collapsed;
            intro.Visibility = place == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (grid.IsVisible && place > 0 && universe > 0 && !testing) request();
        }
        grid.IsVisibleChanged += (_, _) => Sync(); syncContext += Sync; Sync(); return grid;
    }
    readonly List<JsonElement> servers = new(), badges = new();
    readonly StackPanel serverList = Col(), rewardList = Col();
    readonly TextBlock serverStatus = T("Select a game", 13, Dim), rewardStatus = T("Select a game", 13, Dim), progress = T("", 16, Mint, true);
    string serverCursor = "", badgeCursor = "";
    int serverRequest, badgeRequest;
    void ClearServers() { servers.Clear(); serverRequest++; serverCursor = ""; serverList.Children.Clear(); serverStatus.Text = "Search for servers"; }
    void ClearRewards() { badges.Clear(); remaining = "—"; badgeRequest++; badgeCursor = ""; rewardList.Children.Clear(); progress.Text = ""; badgeCount = "—"; rewardStatus.Text = "Load badges"; }
    FrameworkElement Servers()
    {
        var min = Box("0", 55); var max = Box("1000", 66); var free = Box("1", 55); bool desc = false;
        void Draw()
        {
            serverList.Children.Clear();
            if (!int.TryParse(min.Text, out int a) || !int.TryParse(max.Text, out int b) || !int.TryParse(free.Text, out int n) || a < 0 || b < a || n < 0) { serverStatus.Text = "Check filter limits"; return; }
            var view = servers.Where(x => x.N("playing") >= a && x.N("playing") <= b && x.N("maxPlayers") - x.N("playing") >= n).OrderBy(x => desc ? -x.N("playing") : x.N("playing")).ToList();
            serverStatus.Text = $"{view.Count} of {servers.Count} servers       {DateTime.Now:HH:mm}";
            foreach (var j in view.Take(300))
            {
                string id = j.S("id"); long size = j.N("maxPlayers"), used = j.N("playing");
                var seats = Col(T($"{used} / {size}       free {size - used}", 15, Ink, true),
                    new ProgressBar { Maximum = Math.Max(size, 1), Value = used, Height = 4, Foreground = B(Mint), Background = B(Back), Margin = new(0, 5, 0, 4) });
                seats.Width = 195; seats.Margin = new(0, 0, 20, 0);
                var fps = j.TryGetProperty("fps", out var f) && f.TryGetDouble(out var value) ? value.ToString("F0") : "—";
                var quality = T($"{fps} FPS     {j.S("ping")} ms", 13, Dim); quality.Width = 135;
                var copy = Symbol("\uE8C8", "Copy server ID", () => { try { Clipboard.SetText(id); serverStatus.Text = "Server ID copied"; } catch { serverStatus.Text = "Clipboard busy"; } });
                var enter = Btn("Join ↗", () => External($"https://www.roblox.com/games/start?placeId={place}&gameInstanceId={Uri.EscapeDataString(id)}"));
                var line = Row(seats, quality, copy, enter);
                var item = Pad(line, 10); item.Margin = new(0, 0, 0, 5); serverList.Children.Add(item);
            }
            if (view.Count > 300) serverList.Children.Add(T("Showing 300 results. Narrow the filter."));
        }
        void Load(bool next)
        {
            if (place == 0) { serverStatus.Text = "Select a game"; return; }
            if (next && serverCursor == "") { serverStatus.Text = "No more results"; return; }
            if (!next) ClearServers(); int token = ++serverRequest;
            Guard(serverStatus, async () =>
            {
                var data = await Api.Fetch($"games.roblox.com/v1/games/{place}/servers/Public?limit=100&sortOrder={(desc ? "Desc" : "Asc")}&cursor={Uri.EscapeDataString(serverCursor)}");
                if (token != serverRequest) return;
                foreach (var x in data.GetProperty("data").EnumerateArray()) if (!servers.Any(s => s.S("id") == x.S("id"))) servers.Add(x);
                serverCursor = data.S("nextPageCursor"); Draw();
            });
        }
        return GameOnly(Top(Col(Row(T("Players"), min, T("—"), max, T("Free slots"), free, Check("Fullest first", false, v => { desc = v; Load(false); })),
        Row(Btn("Search", () => Load(false), true), Btn("Next 100", () => Load(true)), Btn("Apply", Draw), Btn("Game page", () => { if (place > 0) External($"https://www.roblox.com/games/{place}/#!/game-instances"); })), serverStatus), Scroll(serverList)), "Search public servers", "\uE968", () => { if (servers.Count == 0 && serverStatus.Text != "Loading…") Load(false); });
    }
    FrameworkElement Rewards()
    {
        var search = Box("", 145, "Search by name");
        var mode = new ComboBox { ItemsSource = new[] { "All", "Earned", "Missing", "Unknown", "Disabled", "Tracked" }, SelectedIndex = 0, Width = 114, VerticalAlignment = VerticalAlignment.Center };
        bool rare = false; int count = 60; var earned = new Dictionary<long, string>(); var verified = new HashSet<long>();
        string Key(long id) => signedId == 0 ? $"badge:{universe}:{id}" : $"tracked:{signedId}:{universe}:{id}";
        string status = "";
        void Draw()
        {
            rewardList.Children.Clear();
            int total = 0, done = 0, unknown = 0;
            foreach (var b in badges.Where(b => b.GetProperty("enabled").GetBoolean()))
            {
                total++; long id = b.N("id"); if (earned.ContainsKey(id)) done++; else if (!verified.Contains(id)) unknown++;
            }
            bool complete = unknown == 0 && badgeCursor == "" && badges.Count > 0;
            badgeCount = complete ? $"{done}/{total}" : verified.Count == 0 ? "Unknown" : $"{done} confirmed";
            remaining = complete ? (total - done).ToString() : "—";
            progress.Text = complete ? $"{done} / {total} earned      {remaining} left" + (total > 0 ? $"      {100 * done / total}%" : "") : $"{done} earned     {unknown} unknown     {total} active" + (badgeCursor == "" ? "" : "   Partial list");
            var list = badges.Where(b => b.S("displayName").Contains(search.Text.Trim(), StringComparison.OrdinalIgnoreCase));
            if (rare) list = list.OrderBy(b => b.GetProperty("statistics").GetProperty("winRatePercentage").GetDouble());
            int shown = 0;
            foreach (var b in list)
            {
                var id = b.N("id"); bool on = b.GetProperty("enabled").GetBoolean(), got = earned.ContainsKey(id), known = verified.Contains(id), watch = Get(Key(id)) == "1";
                if (!(mode.SelectedIndex switch { 1 => got, 2 => on && known && !got, 3 => on && !known, 4 => !on, 5 => watch, _ => true })) continue;
                if (++shown > count) { rewardList.Children.Add(Btn("Show more", () => { count += 60; Draw(); })); break; }
                var name = T(b.S("displayName"), 14, Ink, true);
                var state = !on ? "Disabled" : got ? "Earned   " + earned[id].Split('T')[0] : known ? "Missing" : "Unknown";
                var info = Col(Top(T(state, 12, got ? Mint : Dim), name, Dock.Right), T(b.S("displayDescription"), 13, Dim));
                var icon = new Image { Width = 42, Height = 42, Margin = new(0, 0, 10, 0) };
                if (badgeIcons.TryGetValue(id, out var uri)) icon.Source = new System.Windows.Media.Imaging.BitmapImage(uri);
                var mark = IconButton(watch ? "\uE735" : "\uE734", "Track", () => { Put(Key(id), watch ? "0" : "1"); Draw(); });
                var line = Lanes((icon, -1), (info, 0), (mark, -1)); line.Margin = new(0, 7, 10, 7); rewardList.Children.Add(line);
            }
            rewardStatus.Text = status;
        }
        async void Load()
        {
            if (universe == 0) return;
            ClearRewards(); earned.Clear(); verified.Clear(); int token = badgeRequest; long user = signedId, game = universe;
            status = rewardStatus.Text = "Loading…";
            try
            {
                var seen = new HashSet<long>(); var cursors = new HashSet<string>();
                do
                {
                    var data = await Api.Fetch($"badges.roblox.com/v1/universes/{game}/badges?limit=100&sortOrder=Asc&cursor={Uri.EscapeDataString(badgeCursor)}");
                    if (token != badgeRequest) return;
                    foreach (var b in data.GetProperty("data").EnumerateArray()) if (seen.Add(b.N("id"))) badges.Add(b);
                    badgeCursor = data.S("nextPageCursor"); if (!cursors.Add(badgeCursor)) throw new Exception("Repeated page");
                    status = $"Loaded {badges.Count}"; Draw();
                    if (badgeCursor != "") await Task.Delay(350); if (token != badgeRequest) return;
                } while (badgeCursor != "");
                if (user == 0) status = "Connect in Profile to check ownership. Stars track goals.";
                else
                {
                    try
                    {
                        await VerifyAccount(user);
                        foreach (var group in seen.Chunk(50))
                        {
                            if (token != badgeRequest) return;
                            var awards = await AccountGet($"https://badges.roblox.com/v1/users/{user}/badges/awarded-dates?badgeIds={string.Join(",", group)}");
                            if (token != badgeRequest) return;
                            foreach (var result in awards.GetProperty("data").EnumerateArray())
                            {
                                var id = result.N("badgeId"); if (id == 0 || result.S("awardedDate") == "") throw new Exception("Unrecognized award response");
                                earned[id] = result.S("awardedDate");
                            }
                            verified.UnionWith(group); status = $"Checked {verified.Count} of {seen.Count}"; Draw(); await Task.Delay(450);
                        }
                        if (token != badgeRequest) return;
                        var cache = $"awards:{game}:{user}"; var old = Read(cache, Array.Empty<long>());
                        if (Get(cache) != "" && earned.Keys.Except(old).Any()) Notify("Badges", earned.Keys.Except(old).Count() + " newly earned");
                        Save(cache, earned.Keys.ToArray()); status = "Synced   " + DateTime.Now.ToString("HH:mm");
                    }
                    catch (Exception e) { if (token != badgeRequest) return; status = Error(e); }
                }
                Draw();
                foreach (var chunk in seen.Take(300).Chunk(50))
                {
                    if (token != badgeRequest) return;
                    try
                    {
                        var icons = await Api.Fetch($"thumbnails.roblox.com/v1/badges/icons?badgeIds={string.Join(",", chunk)}&size=150x150&format=Png");
                        if (token != badgeRequest) return;
                        foreach (var item in icons.GetProperty("data").EnumerateArray()) if (Uri.TryCreate(item.S("imageUrl"), UriKind.Absolute, out var url) && url.Scheme == "https" && url.Host.EndsWith(".rbxcdn.com")) badgeIcons[item.N("targetId")] = url;
                    }
                    catch { break; }
                }
                if (token == badgeRequest) Draw();
            }
            catch (Exception e) { if (token == badgeRequest) { status = Error(e); Draw(); } }
        }
        syncAwards = Load; search.TextChanged += (_, _) => { count = 60; Draw(); }; mode.SelectionChanged += (_, _) => Draw();
        return GameOnly(Top(Col(progress, Row(Btn("Load", Load, true), search, mode, Check("Rarest first", false, v => { rare = v; Draw(); }), Btn("Profile", () => Select(pages[3]))), rewardStatus), Scroll(rewardList)), "Browse badges", "\uE735", () => { if (badges.Count == 0 && rewardStatus.Text != "Loading…") Load(); });
    }
    readonly Dictionary<long, Uri> badgeIcons = new();
    FrameworkElement Profile()
    {
        var input = profileInput; var info = T("Username or user ID", 14, Dim);
        var body = Col(); int request = 0;
        void Find()
        {
            var value = input.Text.Trim(); if (value == "") return; int token = ++request;
            Guard(info, async () =>
            {
                if (!long.TryParse(value, out var id))
                {
                    var result = await Api.Fetch("users.roblox.com/v1/usernames/users", new { usernames = new[] { value }, excludeBannedUsers = true });
                    id = result.GetProperty("data").EnumerateArray().FirstOrDefault().N("id");
                }
                if (id <= 0) throw new Exception("User not found");
                var profile = await Api.Fetch($"users.roblox.com/v1/users/{id}"); if (token != request) return;
                if (signedId == 0 || signedId == id) { Put("profile", id.ToString()); nick = profile.S("name"); friends = "—"; }
                var avatar = new Image { Width = 84, Height = 84, Margin = new(0, 0, 16, 0) }; Picture(avatar, "users/avatar-headshot?userIds=" + id, -1);
                var created = DateTime.Parse(profile.S("created")); body.Children.Clear();
                body.Children.Add(Pad(Top(avatar, Col(T(profile.S("displayName"), 24, Ink, true), T("@" + nick + "         " + id, 15, Violet), T($"Joined {created:d}       {(DateTime.Now - created).Days} days"), Btn("Open profile", () => External($"https://www.roblox.com/users/{id}/profile"))), Dock.Left)));
                info.Text = "Viewing public profile"; var totals = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 }; body.Children.Add(totals);
                if (profile.S("description") != "") body.Children.Add(Col(Caption("About"), T(profile.S("description"))));
                body.Children.Add(Row(Btn("Friends", () => Select(pages[10])), Btn("Badges", () => Select(pages[2])), Btn("Copy ID", () => Clipboard.SetText(id.ToString())), Btn("Favorites", () => Web($"https://www.roblox.com/users/{id}/favorites"))));
                foreach (var (path, label) in new[] { ("friends", "Friends"), ("followers", "Followers"), ("followings", "Following") })
                {
                    try
                    {
                        var n = (await Api.Fetch($"friends.roblox.com/v1/users/{id}/{path}/count")).S("count"); if (token != request) return;
                        if (path == "friends" && (signedId == 0 || id == signedId)) friends = n; totals.Children.Add(Pad(Col(T(label, 13, Dim), T(n, 18, Ink, true)), 10, "Transparent"));
                    }
                    catch { }
                }
            });
        }
        Enter(input, Find); findProfile = Find;
        var source = new ComboBox { ItemsSource = new[] { "Roblox Player (local session)", "ConBlox Browser" }, SelectedIndex = usePlayerSession ? 0 : 1, Width = 235 };
        source.SelectionChanged += (_, _) =>
        {
            usePlayerSession = source.SelectedIndex == 0; Save("accountSource", usePlayerSession ? "Player" : "Browser");
            ResetAccount(); if (allowSync) ConnectAccount();
        };
        var consent = Check("Sync my Roblox profile, badges and friends", allowSync, SetAccountSync);
        return Scroll(Col(T("Roblox account · ConBlox " + Program.Version, 12, Dim), Row(source, Btn("Connect / refresh", () => { if (!allowSync) { consent.IsChecked = true; SetAccountSync(true); } else ConnectAccount(); }, true), Btn("Sign in in Browser", SignIn)),
            consent, accountStatus, T("Player uses %LOCALAPPDATA%\\Roblox\\LocalStorage\\RobloxCookies.dat. The session stays on this PC and is used only for Roblox requests.", 12, Dim),
            Rule(), Row(input, Btn("Search", Find)), info, body));
    }
}
