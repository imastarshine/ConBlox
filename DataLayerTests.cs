using System.Security.Cryptography;
using System.Text;

static class DataLayerTests
{
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    static JsonElement Json(string value) { using var doc = JsonDocument.Parse(value); return doc.RootElement.Clone(); }
    public static async Task Run()
    {
        ApiData.Invalidate("test:");
        int requests = 0, events = 0;
        var source = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<JsonElement> Fetch() { requests++; return source.Task; }
        using (ApiData.Subscribe("test:shared", e => { events++; }))
        {
            var one = ApiData.Get("test:shared", TimeSpan.FromMinutes(1), Fetch);
            var two = ApiData.Get("test:shared", TimeSpan.FromMinutes(1), Fetch);
            Check(ReferenceEquals(one, two) && requests == 1, "concurrent requests were not coalesced");
            source.SetResult(Json("{\"count\":3}")); await Task.WhenAll(one, two);
            await ApiData.Get("test:shared", TimeSpan.FromMinutes(1), Fetch);
            Check(requests == 1 && events == 1, "cache hit requested the network or fired an event");
            Check(ApiData.TryGet("test:shared", out var cached, out var updated) && cached.N("count") == 3 && updated != default, "cache inspection");
            await ApiData.Get("test:shared", TimeSpan.Zero, () => { requests++; return Task.FromResult(Json("{\"count\":3}")); });
            Check(requests == 2 && events == 2, "expired cache did not refresh");
        }
        await ApiData.Get("test:shared", TimeSpan.Zero, () => Task.FromResult(Json("{\"count\":4}")));
        Check(events == 2, "subscription was not disposed");
        var oldResponse = new TaskCompletionSource<JsonElement>();
        var old = ApiData.Get("test:account:1", TimeSpan.FromMinutes(1), () => oldResponse.Task);
        ApiData.Invalidate("test:account:");
        await ApiData.Get("test:account:1", TimeSpan.FromMinutes(1), () => Task.FromResult(Json("{\"id\":2}")));
        oldResponse.SetResult(Json("{\"id\":1}"));
        try { await old; throw new Exception("invalidated in-flight reply accepted"); } catch (OperationCanceledException) { }
        Check(ApiData.TryGet("test:account:1", out var fresh, out _) && fresh.N("id") == 2, "obsolete account overwrote cache");
        try { await ApiData.Get("test:failure", TimeSpan.FromMinutes(1), () => Task.FromException<JsonElement>(new IOException("offline"))); } catch (IOException) { }
        await ApiData.Get("test:failure", TimeSpan.FromMinutes(1), () => Task.FromResult(Json("{}")));
        bool enabled = false; int cycles = 0;
        ApiData.Schedule("test:cycle", TimeSpan.FromMinutes(1), () => enabled, () => cycles++);
        ApiData.Tick(); Check(cycles == 0, "disabled cycle ran"); enabled = true; ApiData.Tick(); ApiData.Tick();
        Check(cycles == 1, "cycle interval ignored"); enabled = false;

        var tracker = new FriendActivity();
        FriendPresence Presence(int kind, long universe = 0, long place = 0, string location = "") => new(1, kind, location, place, place, universe);
        List<(long Id, string Text, bool Game)> Apply(FriendPresence p) => tracker.Apply(new() { [1] = p });
        Check(Apply(Presence(2, 10, 11, "First game")).Count == 0, "initial snapshot generated spam");
        Check(Apply(Presence(2, 10, 12, "Another place")).Count == 0, "teleport inside universe generated a notification");
        var change = Apply(Presence(2, 20, 21, "Next game"));
        Check(change.Count == 1 && change[0].Game && change[0].Text.Contains("Next game"), "game switch not detected");
        Check(Apply(Presence(2, 20, 21, "Next game")).Count == 0, "duplicate game notification");
        Check(Apply(Presence(2, 0, 21, "Next game")).Count == 0 && Apply(Presence(2, 20, 21, "Next game")).Count == 0, "partial metadata generated a duplicate");
        Apply(Presence(0)); change = Apply(Presence(1)); Check(change.Count == 1 && !change[0].Game, "online transition");
        change = Apply(Presence(2)); Check(change.Count == 1 && change[0].Text == "Started playing a game", "hidden game exposed or missed");
        Check(Apply(Presence(2, 50, 51, "Revealed later")).Count == 0, "revealing a hidden game counted as a switch");
        tracker.Reset(); Check(Apply(Presence(2, 30, 31)).Count == 0, "recovery generated stale notifications");
        Check(tracker.Apply(new() { [1] = Presence(2, 30, 31), [2] = new(2, 2, "New friend", 40, 40, 40) }).Count == 0, "new friend generated historical notification");
        var page = Shell.FriendPageData(Json("{\"PageItems\":[{\"id\":1}],\"NextCursor\":\"next\"}"));
        Check(page.Rows.Length == 1 && page.Cursor == "next", "documented friends pagination");
        page = Shell.FriendPageData(Json("{\"pageItems\":[],\"nextCursor\":null}")); Check(page.Rows.Length == 0 && page.Cursor == "", "empty last page");
        Check(PlayerSession.ExtractCookie("COOK::1\t.ROBLOSECURITY\tTEST-SESSION;") == "TEST-SESSION", "Player cookie parser");
        foreach (var invalid in new[] { "COOK::1\tOtherCookie\tvalue;", "\t.ROBLOSECURITY\tbad\r\nInjected: value;", "\t.ROBLOSECURITY\tfirst;\t.ROBLOSECURITY\tsecond;" })
        {
            bool rejected = false; try { PlayerSession.ExtractCookie(invalid); } catch { rejected = true; }
            Check(rejected, "invalid or ambiguous Player cookie accepted");
        }
        Check(PlayerSession.Allowed(new Uri("https://presence.roblox.com/v1/presence/users")), "Roblox host blocked");
        foreach (var url in new[] { "http://users.roblox.com", "https://roblox.com.evil.example", "https://evilroblox.com", "https://users.roblox.com:444", "https://user@users.roblox.com" })
            Check(!PlayerSession.Allowed(new Uri(url)), "credential destination accepted: " + url);
        string fixture = Path.Combine(Path.GetTempPath(), "ConBlox-cookie-test-" + Guid.NewGuid() + ".dat");
        try
        {
            var encrypted = ProtectedData.Protect(Encoding.UTF8.GetBytes("COOK::1\t.ROBLOSECURITY\tTEST-SESSION;"), null, DataProtectionScope.CurrentUser);
            File.WriteAllText(fixture, JsonSerializer.Serialize(new { CookiesVersion = "1", CookiesData = Convert.ToBase64String(encrypted) }));
            using var session = new PlayerSession(); Check(session.Load(fixture) && !session.Load(fixture), "DPAPI load or session change detection");
            session.Clear(); Check(session.Load(fixture), "session clear");
        }
        finally { File.Delete(fixture); }
        ApiData.Invalidate("test:");
    }
    public static async Task CheckPlayer(string? path)
    {
        using var session = new PlayerSession(); session.Load(path);
        var identity = await session.Fetch("https://users.roblox.com/v1/users/authenticated");
        long id = identity.N("id"); Check(id > 0, "Player is not signed in");
        var ids = new HashSet<long>(); var seen = new HashSet<string>(); string cursor = "";
        do
        {
            var page = Shell.FriendPageData(await session.Fetch($"https://friends.roblox.com/v1/users/{id}/friends/find?limit=50&cursor={Uri.EscapeDataString(cursor)}"));
            foreach (var item in page.Rows) if (item.N("id") > 0) ids.Add(item.N("id"));
            cursor = page.Cursor;
            Check(cursor == "" || seen.Add(cursor), "Repeated friends cursor");
        } while (cursor != "");
        foreach (var chunk in ids.Chunk(100))
        {
            var names = await Api.Fetch("users.roblox.com/v1/users", new { userIds = chunk, excludeBannedUsers = false });
            Check(names.GetProperty("data").ValueKind == JsonValueKind.Array, "Friend names unavailable");
            var presence = await session.Fetch("https://presence.roblox.com/v1/presence/users", new { userIds = chunk });
            Check(presence.GetProperty("userPresences").GetArrayLength() == chunk.Length, "Incomplete presence response");
        }
        File.WriteAllText("session-check.log", $"OK: Player authenticated; complete friend list: {ids.Count}; names and presence: available. No credentials or profile data logged.");
    }
}
