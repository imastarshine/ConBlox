using System.Net.Http;

// Every API consumer goes through this cache, including authenticated consumers.
// Entries are scoped by session; credentials never become cache keys or values.
static class ApiData
{
    public sealed record Change(string Key, JsonElement Value, DateTimeOffset UpdatedAt);
    sealed record Entry(JsonElement Value, DateTimeOffset UpdatedAt);
    sealed record Flight(Task<JsonElement> Task, object Owner);
    sealed class Subscription(Action dispose) : IDisposable { public void Dispose() => dispose(); }
    sealed class Cycle(TimeSpan interval, Func<bool> enabled, Action refresh)
    {
        public TimeSpan Interval = interval;
        public Func<bool> Enabled = enabled;
        public Action Refresh = refresh;
        public DateTimeOffset Due;
    }
    static readonly object gate = new();
    static readonly Dictionary<string, Entry> entries = new();
    static readonly Dictionary<string, Flight> pending = new();
    static readonly Dictionary<string, Cycle> cycles = new();
    static readonly Dictionary<string, List<Action<Change>>> listeners = new();
    const int Capacity = 2048;
    public static bool TryGet(string key, out JsonElement value, out DateTimeOffset updatedAt)
    {
        lock (gate)
        {
            if (entries.TryGetValue(key, out var item)) { value = item.Value; updatedAt = item.UpdatedAt; return true; }
            value = default; updatedAt = default; return false;
        }
    }
    public static Task<JsonElement> Get(string key, TimeSpan lifetime, Func<Task<JsonElement>> fetch)
    {
        TaskCompletionSource<JsonElement> result;
        object owner = new();
        lock (gate)
        {
            if (entries.TryGetValue(key, out var item) && DateTimeOffset.UtcNow - item.UpdatedAt < lifetime) return Task.FromResult(item.Value);
            if (pending.TryGetValue(key, out var flight)) return flight.Task;
            result = new(TaskCreationOptions.RunContinuationsAsynchronously);
            pending[key] = new(result.Task, owner);
        }
        _ = Load(); return result.Task;
        async Task Load()
        {
            try
            {
                var value = (await fetch()).Clone();
                List<Action<Change>> callbacks = new();
                var now = DateTimeOffset.UtcNow;
                lock (gate)
                {
                    // Invalidating a scope also makes in-flight replies obsolete.
                    if (!pending.TryGetValue(key, out var current) || current.Owner != owner) throw new OperationCanceledException();
                    if (entries.Count >= Capacity && !entries.ContainsKey(key)) entries.Remove(entries.MinBy(x => x.Value.UpdatedAt).Key);
                    entries[key] = new(value, now);
                    if (listeners.TryGetValue(key, out var subscribed)) callbacks = subscribed.ToList();
                }
                foreach (var callback in callbacks) try { callback(new(key, value, now)); } catch { /* A view cannot break the cache. */ }
                result.TrySetResult(value);
            }
            catch (Exception e) { result.TrySetException(e); }
            finally { lock (gate) if (pending.TryGetValue(key, out var current) && current.Owner == owner) pending.Remove(key); }
        }
    }
    public static IDisposable Subscribe(string key, Action<Change> changed)
    {
        lock (gate) { if (!listeners.TryGetValue(key, out var list)) listeners[key] = list = new(); list.Add(changed); }
        return new Subscription(() => { lock (gate) if (listeners.TryGetValue(key, out var list)) { list.Remove(changed); if (list.Count == 0) listeners.Remove(key); } });
    }
    public static void Invalidate(string prefix)
    {
        lock (gate)
        {
            foreach (var key in entries.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray()) entries.Remove(key);
            foreach (var key in pending.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray()) pending.Remove(key);
        }
    }
    public static void Schedule(string name, TimeSpan interval, Func<bool> enabled, Action refresh)
    { cycles[name] = new(interval, enabled, refresh); }
    public static void Tick()
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var cycle in cycles.Values.ToArray())
        {
            if (!cycle.Enabled() || cycle.Due > now) continue;
            cycle.Due = now + cycle.Interval; cycle.Refresh();
        }
    }
    public static TimeSpan Lifetime(string url)
    {
        if (url.Contains("/presence/") || url.Contains("/friends/online")) return TimeSpan.FromSeconds(25);
        if (url.Contains("/servers/")) return TimeSpan.FromSeconds(20);
        if (url.Contains("/users/authenticated")) return TimeSpan.FromSeconds(15);
        if (url.Contains("api.mymemory.translated.net")) return TimeSpan.FromHours(24);
        if (url.Contains("thumbnails.roblox.com") || url.Contains("/universes/v1/places/")) return TimeSpan.FromHours(6);
        if (url.Contains("/friends") || url.Contains("/users/") || url.Contains("/badges")) return TimeSpan.FromMinutes(5);
        return TimeSpan.FromSeconds(45);
    }
}

// All HttpClient traffic uses one dispatcher: bounded concurrency, host-wide
// Retry-After, no redirects carrying credentials, and a single timeout policy.
static class ApiTransport
{
    static readonly HttpClient http = new(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(16) };
    static readonly System.Threading.SemaphoreSlim slots = new(3, 3);
    static readonly object gate = new();
    static readonly Dictionary<string, DateTimeOffset> retry = new();
    public static async Task<JsonElement> Send(string url, object? post = null, string? cookie = null, System.Threading.CancellationToken cancellation = default)
    {
        var uri = new Uri(url);
        bool publicTranslation = cookie == null && uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo == "" && uri.Host == "api.mymemory.translated.net";
        if (!PlayerSession.Allowed(uri) && !publicTranslation) throw new Exception("Unsupported API address.");
        await slots.WaitAsync(cancellation);
        try
        {
            lock (gate) if (retry.TryGetValue(uri.Host, out var until) && until > DateTimeOffset.UtcNow) throw new RobloxAccessException(429);
            string csrf = "";
            for (int attempt = 0; ; attempt++)
            {
                using var req = new HttpRequestMessage(post == null ? HttpMethod.Get : HttpMethod.Post, uri);
                if (cookie != null) req.Headers.Add("Cookie", ".ROBLOSECURITY=" + cookie);
                if (post != null)
                {
                    req.Content = new StringContent(JsonSerializer.Serialize(post), System.Text.Encoding.UTF8, "application/json");
                    if (csrf != "") req.Headers.Add("X-CSRF-TOKEN", csrf);
                }
                using var response = await http.SendAsync(req, cancellation);
                if ((int)response.StatusCode == 403 && post != null && attempt == 0 && response.Headers.TryGetValues("x-csrf-token", out var tokens))
                { csrf = tokens.First(); continue; }
                if ((int)response.StatusCode == 429)
                {
                    var next = response.Headers.RetryAfter?.Date ?? DateTimeOffset.UtcNow.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromMinutes(1));
                    lock (gate) retry[uri.Host] = next;
                }
                if (!response.IsSuccessStatusCode) throw new RobloxAccessException((int)response.StatusCode);
                using var doc = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellation), cancellationToken: cancellation); return doc.RootElement.Clone();
            }
        }
        finally { slots.Release(); }
    }
}
