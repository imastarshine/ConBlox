sealed record FriendPresence(long Id, int Kind, string Location, long Place, long Root, long Universe)
{
    public bool Online => Kind is 1 or 2 or 3;
    public bool InGame => Kind == 2;
    public string Game => string.IsNullOrWhiteSpace(Location) ? "a game" : Location;
    public bool DifferentGame(FriendPresence other) =>
        Universe > 0 && other.Universe > 0 ? Universe != other.Universe :
        Root > 0 && other.Root > 0 ? Root != other.Root :
        Place > 0 && other.Place > 0 && Universe == 0 && other.Universe == 0 ? Place != other.Place : false;
    public static FriendPresence Parse(JsonElement data) => new(data.N("userId"), (int)data.N("userPresenceType"), data.S("lastLocation"), data.N("placeId"), data.N("rootPlaceId"), data.N("universeId"));
}
sealed class FriendActivity
{
    Dictionary<long, FriendPresence>? previous;
    public void Reset() => previous = null;
    public List<(long Id, string Text, bool Game)> Apply(Dictionary<long, FriendPresence> current)
    {
        var changes = new List<(long, string, bool)>();
        if (previous != null) foreach (var (id, now) in current)
        {
            if (!previous.TryGetValue(id, out var before)) continue;
            if (now.InGame && (!before.InGame || now.DifferentGame(before)))
                changes.Add((id, "Started playing " + now.Game, true));
            else if (now.Online && !before.Online) changes.Add((id, "Is now online", false));
        }
        previous = new(current); return changes;
    }
}
partial class Shell
{
    readonly List<(long id, string user, string display)> people = new();
    readonly Dictionary<long, string> friendImages = new();
    readonly Dictionary<string, System.Windows.Media.Imaging.BitmapImage> friendPortraits = new();
    Dictionary<long, FriendPresence> friendPresence = new();
    readonly FriendActivity friendActivity = new();
    readonly StackPanel peopleRows = Col();
    readonly TextBlock friendsInfo = T("Connect Roblox Player in Profile to load your friends", 13, Dim);
    readonly TextBox friendFilter = Box("", double.NaN, "Search friends");
    readonly ComboBox friendMode = new() { ItemsSource = new[] { "All", "Online", "Favorites", "In game" }, SelectedIndex = 0, Width = 92, VerticalAlignment = VerticalAlignment.Center };
    int peopleToken;
    bool friendsLoading, rosterKnown, presenceFresh;
    DateTimeOffset rosterUpdated, presenceUpdated;
    void ClearFriends()
    {
        peopleToken++; friendsLoading = false; rosterKnown = presenceFresh = false;
        rosterUpdated = presenceUpdated = default;
        people.Clear(); peopleRows.Children.Clear(); friendPresence.Clear(); friendImages.Clear(); friendPortraits.Clear(); friendActivity.Reset();
        ClearFriendNotifications(); onlineFriends = friends = "—";
        friendsInfo.Text = "Connect Roblox Player in Profile to load your friends";
    }
    void DrawFriends()
    {
        peopleRows.Children.Clear();
        bool Favorite(long id) => Read($"favorite:{signedId}:{id}", false);
        var list = people.Where(p => (p.user + " " + p.display).Contains(friendFilter.Text.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p => presenceFresh && friendPresence.GetValueOrDefault(p.id)?.InGame == true)
            .ThenByDescending(p => presenceFresh && friendPresence.GetValueOrDefault(p.id)?.Online == true)
            .ThenByDescending(p => Favorite(p.id)).ThenBy(p => p.display).ToArray();
        foreach (var p in list)
        {
            var status = presenceFresh ? friendPresence.GetValueOrDefault(p.id) : null;
            bool favorite = Favorite(p.id);
            if (friendMode.SelectedIndex == 1 && status?.Online != true || friendMode.SelectedIndex == 2 && !favorite || friendMode.SelectedIndex == 3 && status?.InGame != true) continue;
            var avatar = FriendAvatar(p.id, 32); avatar.Margin = new(0, 0, 8, 0);
            var name = T(p.display, 13, Ink, true); name.TextTrimming = TextTrimming.CharacterEllipsis; name.TextWrapping = TextWrapping.NoWrap; name.Margin = new(0);
            string activity = status == null ? "Status unavailable" : status.InGame ? "Playing " + status.Game : status.Kind == 3 ? "In Studio" : status.Online ? "Online" : "Offline";
            var presence = T(activity, 11, status?.Online == true ? Mint : Dim);
            presence.Margin = new(0, 2, 0, 0); presence.TextWrapping = TextWrapping.NoWrap; presence.TextTrimming = TextTrimming.CharacterEllipsis;
            var label = Col(name, presence); label.VerticalAlignment = VerticalAlignment.Center; label.ToolTip = p.display + " · @" + p.user + "\n" + activity;
            var key = $"favorite:{signedId}:{p.id}";
            var star = IconButton(favorite ? "\uE735" : "\uE734", "Favorite", () => { Save(key, !favorite); DrawFriends(); });
            var profile = IconButton("\uE8A7", "Roblox profile / join if available", () => Web($"https://www.roblox.com/users/{p.id}/profile"));
            foreach (var button in new[] { profile, star }) { button.Width = button.Height = 24; button.Margin = new(2, 0, 0, 0); }
            var line = Lanes((avatar, -1), (label, 0), (profile, -1), (star, -1));
            var card = new Border { Child = line, Padding = new(6), Margin = new(0, 1, 0, 1), CornerRadius = new(4), Background = B(Card) }; peopleRows.Children.Add(card);
        }
        if (peopleRows.Children.Count == 0) peopleRows.Children.Add(T(!rosterKnown ? "Connect your account in Profile to see friends." : people.Count == 0 ? "No friends yet." : "No friends match this filter.", 13, Dim));
        if (activeNotification is { Category: "Friends" } notification) DrawNotification(notification);
    }
    FrameworkElement FriendAvatar(long id, double size)
    {
        var image = new Image { Width = size, Height = size, Stretch = Stretch.UniformToFill };
        if (friendImages.TryGetValue(id, out var url))
        {
            if (!friendPortraits.TryGetValue(url, out var portrait))
                friendPortraits[url] = portrait = new System.Windows.Media.Imaging.BitmapImage(new Uri(url));
            image.Source = portrait;
        }
        return new Border { Width = size, Height = size, Child = image.Source == null ? Glyph("\uE77B", size * .5, Dim) : image,
            Background = B(Raised), CornerRadius = new(6), Margin = new(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    }
    internal static (JsonElement[] Rows, string Cursor) FriendPageData(JsonElement data)
    {
        JsonElement rows = default; string cursor = "";
        foreach (var property in data.EnumerateObject())
        {
            if (property.Name.Equals("pageItems", StringComparison.OrdinalIgnoreCase) || property.Name == "data") rows = property.Value;
            if (property.Name.Equals("nextCursor", StringComparison.OrdinalIgnoreCase) || property.Name == "nextPageCursor") cursor = property.Value.ValueKind == JsonValueKind.Null ? "" : property.Value.ToString();
        }
        if (rows.ValueKind != JsonValueKind.Array) throw new Exception("Unexpected Roblox friends response");
        return (rows.EnumerateArray().ToArray(), cursor);
    }
    async void RefreshFriends(bool force = false)
    {
        if (!allowSync || signedId == 0 || friendsLoading || quitting) return;
        int token = ++peopleToken; long id = signedId; friendsLoading = true;
        friendsInfo.Text = rosterKnown ? "Updating friends…" : "Loading friends…";
        try
        {
            if (usePlayerSession)
            {
                bool changed;
                try { changed = playerSession.Load(); }
                catch (Exception e) { ResetAccount(); accountStatus.Text = friendsInfo.Text = Error(e); return; }
                if (changed) { ConnectAccount(); return; }
            }
            await VerifyAccount(id); if (token != peopleToken) return;
            if (force) { InvalidateAccount($"https://friends.roblox.com/v1/users/{id}/friends/find"); InvalidateAccount("https://presence.roblox.com/v1/presence/users"); }
            var roster = people.ToList();
            if (force || !rosterKnown || DateTimeOffset.UtcNow - rosterUpdated >= TimeSpan.FromMinutes(5))
            {
                var ids = new HashSet<long>(); var seen = new HashSet<string>(); string cursor = "";
                do
                {
                    var page = FriendPageData(await AccountGet($"https://friends.roblox.com/v1/users/{id}/friends/find?limit=50&cursor={Uri.EscapeDataString(cursor)}"));
                    if (token != peopleToken) return;
                    foreach (var item in page.Rows) if (item.N("id") > 0) ids.Add(item.N("id"));
                    cursor = page.Cursor;
                    if (cursor != "" && !seen.Add(cursor)) throw new Exception("Roblox repeated a friends page. Retry later.");
                } while (cursor != "");
                roster.Clear();
                foreach (var chunk in ids.ToArray().Chunk(100))
                {
                    var users = await Api.Fetch("users.roblox.com/v1/users", new { userIds = chunk, excludeBannedUsers = false });
                    if (token != peopleToken) return;
                    foreach (var user in users.GetProperty("data").EnumerateArray())
                    {
                        long uid = user.N("id"); if (!ids.Remove(uid)) continue;
                        string name = user.S("name"), display = user.S("displayName"); roster.Add((uid, name, display == "" ? name : display));
                    }
                }
                foreach (var uid in ids) roster.Add((uid, uid.ToString(), uid.ToString()));
                // Commit only a complete roster; a failed page never removes friends.
                people.Clear(); people.AddRange(roster); rosterKnown = true; rosterUpdated = DateTimeOffset.UtcNow;
                friends = people.Count.ToString(); DrawFriends();
            }
            var snapshot = new Dictionary<long, FriendPresence>();
            foreach (var chunk in roster.Select(p => p.id).Chunk(100))
            {
                var data = await AccountGet("https://presence.roblox.com/v1/presence/users", new { userIds = chunk });
                if (token != peopleToken) return;
                foreach (var item in data.GetProperty("userPresences").EnumerateArray())
                { var status = FriendPresence.Parse(item); if (chunk.Contains(status.Id)) snapshot[status.Id] = status; }
            }
            if (snapshot.Count != roster.Count) throw new Exception("Roblox returned incomplete presence data. Retrying later.");
            if (!usePlayerSession) { await VerifyAccount(id); if (token != peopleToken) return; }
            var changes = friendActivity.Apply(snapshot);
            friendPresence = snapshot; presenceFresh = true; presenceUpdated = DateTimeOffset.Now;
            onlineFriends = snapshot.Values.Count(p => p.Online).ToString();
            friendsInfo.Text = $"{people.Count} friends · {onlineFriends} online";
            friendsInfo.ToolTip = $"Updated {presenceUpdated:HH:mm:ss}";
            DrawFriends();
            foreach (var change in changes)
            {
                if (!Read(change.Game ? "friendNotify:games" : "friendNotify:online", true)) continue;
                var person = people.First(p => p.id == change.Id);
                Notify("Friends", change.Text, person.display, person.id);
            }
            foreach (var chunk in people.Select(p => p.id).Where(uid => !friendImages.ContainsKey(uid)).Chunk(50).ToArray())
            {
                try
                {
                    var images = await Api.Fetch($"thumbnails.roblox.com/v1/users/avatar-headshot?userIds={string.Join(",", chunk)}&size=100x100&format=Png");
                    if (token != peopleToken) return;
                    foreach (var item in images.GetProperty("data").EnumerateArray())
                        if (Uri.TryCreate(item.S("imageUrl"), UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host.EndsWith(".rbxcdn.com", StringComparison.OrdinalIgnoreCase)) friendImages[item.N("targetId")] = uri.AbsoluteUri;
                }
                catch { break; }
            }
            if (token == peopleToken) DrawFriends();
        }
        catch (Exception e)
        {
            if (token != peopleToken) return;
            if (e is AccountChangedException) { ConnectAccount(); return; }
            if (e is RobloxAccessException { Status: 401 } || usePlayerSession && e is not RobloxAccessException && !rosterKnown)
            { ResetAccount(); accountStatus.Text = Error(e); }
            presenceFresh = false; onlineFriends = "—"; friendActivity.Reset();
            friendsInfo.Text = Error(e) + (presenceUpdated == default ? "" : $" · last update {presenceUpdated:HH:mm:ss}"); DrawFriends();
        }
        finally { if (token == peopleToken) friendsLoading = false; }
    }
    FrameworkElement FriendsPage()
    {
        friendFilter.TextChanged += (_, _) => DrawFriends(); friendMode.SelectionChanged += (_, _) => DrawFriends();
        friendFilter.Height = 30; friendFilter.Padding = new(8, 3, 8, 3); friendFilter.Margin = new(0, 0, 6, 0);
        friendMode.Height = 30; friendMode.FontSize = 12; friendMode.Margin = new(0, 0, 4, 0);
        var refresh = IconButton("\uE72C", "Refresh friends", () => RefreshFriends(true));
        var account = IconButton("\uE77B", "Profile / connect", () => Select(pages[3]));
        foreach (var button in new[] { refresh, account }) { button.Width = 26; button.Height = 30; button.Margin = new(0); }
        var options = Row(Check("Game notifications", Read("friendNotify:games", true), v => Save("friendNotify:games", v)),
            Check("Online notifications", Read("friendNotify:online", true), v => Save("friendNotify:online", v)));
        for (int i = 0; i < options.Children.Count; i++)
        {
            var option = (CheckBox)options.Children[i]; option.FontSize = 12; option.Margin = new(0, 3, i == 0 ? 18 : 0, 5);
        }
        friendsInfo.FontSize = 11; friendsInfo.Margin = new(0, 5, 0, 1);
        var body = Top(Col(Lanes((friendFilter, 0), (friendMode, -1), (refresh, -1), (account, -1)), friendsInfo, options), Scroll(peopleRows));
        body.IsVisibleChanged += (_, _) => { if (body.IsVisible && !rosterKnown && !testing) RefreshFriends(); };
        DrawFriends(); return body;
    }
}
