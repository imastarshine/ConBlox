using Microsoft.Web.WebView2.Wpf;
using Microsoft.Web.WebView2.Core;

partial class Shell
{
    // Browser sync is an optional alternative to the local Player session.
    readonly WebView2CompositionControl accountView = new()
    {
        Width = 1,
        Height = 1,
        IsHitTestVisible = false,
        Focusable = false,
        IsTabStop = false,
        CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = Path.Combine(Home, "WebView") }
    };
    readonly System.Threading.SemaphoreSlim requestGate = new(1, 1);
    bool allowSync = Read("accountSync", false);
    bool usePlayerSession = Read("accountSource", "Player") == "Player";
    readonly PlayerSession playerSession = new();
    System.Threading.CancellationTokenSource accountCancellation = new();
    bool connecting;
    bool playerCookieInBrowser;
    void RemovePlayerBrowserSession()
    {
        if (!playerCookieInBrowser) return;
        var core = accountView.CoreWebView2 ?? BrowserViews().Select(t => t.CoreWebView2).FirstOrDefault(c => c != null);
        core?.CookieManager.DeleteCookiesWithDomainAndPath(".ROBLOSECURITY", ".roblox.com", "/");
        playerCookieInBrowser = false;
    }
    void ApplyPlayerBrowserSession(CoreWebView2 core)
    {
        if (!allowSync || !usePlayerSession || signedId <= 0) return;
        playerSession.ApplyToBrowser(core.CookieManager); playerCookieInBrowser = true;
    }
    void ResetAccount()
    {
        connecting = false;
        RemovePlayerBrowserSession();
        accountCancellation.Cancel(); accountCancellation.Dispose(); accountCancellation = new();
        ApiData.Invalidate("account:"); authRevision++; signedId = 0;
        ClearFriends(); ClearRewards(); playerSession.Clear();
    }
    void SetAccountSync(bool enabled)
    {
        allowSync = enabled; Save("accountSync", enabled);
        if (enabled) ConnectAccount();
        else { ResetAccount(); accountStatus.Text = "Account sync off"; }
    }
    string AccountKey(string url, object? post = null) => $"account:{authRevision}:" + url + (post == null ? "" : ":" + JsonSerializer.Serialize(post));
    void InvalidateAccount(string url) => ApiData.Invalidate($"account:{authRevision}:" + url);
    long signedId;
    int authRevision;
    readonly TextBlock accountStatus = T("Account sync off", 13, Dim);
    readonly TextBox profileInput = Box(Get("profile"), 185, "Username or ID");
    Action? findProfile, syncAwards;
    static readonly string IdentityUrl = "https://users.roblox.com/v1/users/authenticated";
    async Task<JsonElement> AccountGet(string url, object? post = null)
    {
        if (!allowSync) throw new Exception("Enable account sync in Profile");
        if (!PlayerSession.Allowed(new Uri(url))) throw new Exception("Expected a Roblox API address");
        int rev = authRevision;
        var cancellation = accountCancellation.Token;
        var result = await ApiData.Get(AccountKey(url, post), ApiData.Lifetime(url), async () =>
        {
            if (!allowSync || rev != authRevision || quitting) throw new OperationCanceledException();
            return usePlayerSession ? await playerSession.Fetch(url, post, cancellation) : await BrowserAccountRequest(url, post, cancellation);
        });
        if (!allowSync || rev != authRevision || quitting) throw new OperationCanceledException();
        return result;
    }
    async Task<JsonElement> BrowserAccountRequest(string url, object? post, System.Threading.CancellationToken cancellation)
    {
        if (!allowSync) throw new Exception("Enable browser sync in Profile");
        int rev = authRevision;
        await requestGate.WaitAsync(cancellation);
        try
        {
            if (!allowSync || rev != authRevision) throw new OperationCanceledException();
            await accountView.EnsureCoreWebView2Async();
            var core = accountView.CoreWebView2;
            core.Settings.IsScriptEnabled = false; core.Settings.AreHostObjectsAllowed = false; core.Settings.IsWebMessageEnabled = false;
            var reply = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Start(object? sender, CoreWebView2NavigationStartingEventArgs e) { if (e.Uri != url) { e.Cancel = true; reply.TrySetException(new Exception("Sign in to Roblox and retry")); } }
            async void Response(object? sender, CoreWebView2WebResourceResponseReceivedEventArgs e)
            {
                if (e.Request.Uri != url || e.Request.Method != (post == null ? "GET" : "POST") || reply.Task.IsCompleted) return;
                try
                {
                    int code = e.Response.StatusCode;
                    if (code != 200) throw new RobloxAccessException(code);
                    if (!e.Response.Headers.GetHeader("Content-Type").Contains("application/json", StringComparison.OrdinalIgnoreCase)) throw new Exception("Expected Roblox data");
                    using var stream = await e.Response.GetContentAsync();
                    using var bytes = new MemoryStream(); stream.CopyTo(bytes); bytes.Position = 0; using var doc = JsonDocument.Parse(bytes); reply.TrySetResult(doc.RootElement.Clone());
                }
                catch (Exception ex) { reply.TrySetException(ex); }
            }
            core.NavigationStarting += Start; core.WebResourceResponseReceived += Response;
            try
            {
                using var body = post == null ? null : new MemoryStream(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(post)));
                var request = core.Environment.CreateWebResourceRequest(url, post == null ? "GET" : "POST", body, post == null ? "" : "Content-Type: application/json\r\n");
                core.NavigateWithWebResourceRequest(request);
                var result = await reply.Task.WaitAsync(TimeSpan.FromSeconds(16), cancellation);
                if (!allowSync || rev != authRevision) throw new OperationCanceledException();
                return result;
            }
            finally { core.NavigationStarting -= Start; core.WebResourceResponseReceived -= Response; core.Stop(); }
        }
        finally { requestGate.Release(); }
    }
    async Task VerifyAccount(long expected)
    {
        InvalidateAccount(IdentityUrl);
        if (expected <= 0 || (await AccountGet(IdentityUrl)).N("id") != expected) throw new AccountChangedException();
    }
    void StartAccount()
    {
        if (allowSync) ConnectAccount();
        else if (profileInput.Text != "") findProfile?.Invoke();
        if (!Read("intro6", false))
        {
            Save("intro6", true); Restore(); Select(pages[3]);
            ShowPopup("Welcome to ConBlox", Col(T("Connect your Roblox Player session to see friends and get notifications when they start a game.", 14, Dim), Rule(),
                Row(Btn("Connect Roblox Player", () => { ClosePopup(); usePlayerSession = true; Save("accountSource", "Player"); SetAccountSync(true); }, true), Btn("Continue offline", ClosePopup))));
        }
    }
    void SignIn() { Web("https://www.roblox.com/login"); }
    sealed class AccountChangedException : Exception { public AccountChangedException() : base("Account changed. Reconnecting…") { } }
    async void ConnectAccount()
    {
        if (!allowSync) { accountStatus.Text = "Enable account sync first"; return; }
        ResetAccount(); int token = authRevision; connecting = true;
        accountStatus.Text = usePlayerSession ? "Connecting to Roblox Player…" : "Checking Browser sign-in…";
        try
        {
            if (usePlayerSession) playerSession.Load();
            var data = await AccountGet(IdentityUrl);
            if (token != authRevision) return;
            var id = data.N("id"); if (id <= 0) throw new Exception("Sign in to Roblox and reconnect");
            signedId = id; profileInput.Text = id.ToString();
            if (usePlayerSession)
            {
                try
                {
                    await accountView.EnsureCoreWebView2Async();
                    if (token != authRevision || quitting) return;
                    ApplyPlayerBrowserSession(accountView.CoreWebView2);
                    foreach (var view in BrowserViews())
                        if (view.CoreWebView2 is { } browser && Uri.TryCreate(browser.Source, UriKind.Absolute, out var address) && PlayerSession.Allowed(address)) browser.Reload();
                }
                catch (Exception e) { webState.Text = "Browser sign-in: " + Error(e); }
            }
            if (token != authRevision || quitting) return;
            accountStatus.Text = "Connected as @" + data.S("name") + (usePlayerSession ? " · Roblox Player" : " · Browser");
            findProfile?.Invoke(); RefreshFriends();
            if (universe > 0 && (pages[2].Open || pages[2].Pinned)) syncAwards?.Invoke();
        }
        catch (Exception e) { if (token == authRevision) { playerSession.Clear(); accountStatus.Text = Error(e); friendsInfo.Text = accountStatus.Text; } }
        finally { if (token == authRevision) connecting = false; }
    }
}
