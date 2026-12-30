using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

partial class Shell
{
    WebView2CompositionControl? hudBrowser;
    bool hudBrowserInitializing;
    bool hudBrowserNavigationPaused;
    string hudBrowserRequested = "", hudBrowserFailure = "", hudBrowserAttempted = "";
    readonly TextBlock hudBrowserMessage = T("Loading HUD page…", 13, Dim);
    readonly Border hudBrowserParking = new() { Width = 1, Height = 1, Opacity = 0, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
    static bool TryHudUrl(string input, out string address)
    {
        address = ""; input = input.Trim();
        if (input.Length == 0) return true;
        if (input.Length > 4096 || input.Any(char.IsControl)) return false;
        string candidate = input.Contains("://") ? input : "https://" + input;
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https") || uri.Host == "" || uri.UserInfo != "") return false;
        address = uri.AbsoluteUri; return true;
    }
    bool FixedBrowserHud => tiles.Count > 5 && !string.IsNullOrWhiteSpace(tiles[5].Spec.Url);
    IEnumerable<WebView2CompositionControl> BrowserViews() => hudBrowser is { } hud ? tabs.Append(hud).ToArray() : tabs.ToArray();
    void EnsureBrowserHud()
    {
        if (quitting || hudBrowserNavigationPaused || tiles.Count <= 5 || !pages[5].Pinned || testing && !Environment.GetCommandLineArgs().Contains("--online")) return;
        if (!FixedBrowserHud) { EnsureTab(); return; }
        if (!TryHudUrl(tiles[5].Spec.Url, out var address)) { hudBrowserFailure = "Enter a valid HTTP or HTTPS URL in Browser HUD settings."; return; }
        if (hudBrowser == null)
        {
            hudBrowser = new() { CreationProperties = new CoreWebView2CreationProperties { UserDataFolder = Path.Combine(Home, "WebView") }, IsHitTestVisible = false, Focusable = false, IsTabStop = false };
            hudBrowserParking.Child = hudBrowser;
        }
        if (hudBrowser.CoreWebView2 == null)
        {
            if (hudBrowserFailure != "" && hudBrowserAttempted == address) return;
            if (!hudBrowserInitializing) { hudBrowserAttempted = address; hudBrowserFailure = ""; InitializeHudBrowser(hudBrowser); }
            return;
        }
        if (hudBrowserRequested == address) return;
        hudBrowserRequested = address; hudBrowserFailure = ""; hudBrowser.CoreWebView2.Navigate(address);
    }
    async void InitializeHudBrowser(WebView2CompositionControl view)
    {
        hudBrowserInitializing = true;
        try
        {
            await view.EnsureCoreWebView2Async(); if (quitting || view != hudBrowser) return;
            var core = view.CoreWebView2; core.Settings.AreHostObjectsAllowed = false; core.Settings.IsWebMessageEnabled = false;
            ApplyPlayerBrowserSession(core);
            core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            core.DownloadStarting += (_, e) => e.Cancel = true;
            core.NewWindowRequested += (_, e) => e.Handled = true;
            core.NavigationStarting += (_, e) => { if (!Allowed(e.Uri)) e.Cancel = true; };
            EnsureBrowserHud(); SyncHud();
        }
        catch (Exception e) { if (!quitting && view == hudBrowser) { hudBrowserFailure = "HUD page: " + Error(e); SyncHud(); } }
        finally { if (view == hudBrowser) hudBrowserInitializing = false; }
    }
    void ReleaseHudBrowser()
    {
        var view = hudBrowser; hudBrowser = null; hudBrowserInitializing = false;
        hudBrowserRequested = hudBrowserFailure = hudBrowserAttempted = "";
        if (view == null) return;
        if (tiles[5].Face.Child == view) tiles[5].Face.Child = null;
        if (hudBrowserParking.Child == view) hudBrowserParking.Child = null;
        view.Dispose();
    }
    void SyncBrowserHud(bool view)
    {
        if (tiles.Count <= 5) return;
        if (!pages[5].Pinned && hudBrowser != null) ReleaseHudBrowser();
        var face = tiles[5].Face; bool showHud = view && pages[5].Pinned;
        if (showHud) EnsureBrowserHud();
        UIElement? content = showHud ? FixedBrowserHud ? hudBrowserFailure == "" ? hudBrowser ?? (UIElement)hudBrowserMessage : hudBrowserMessage : tab : null;
        hudBrowserMessage.Text = hudBrowserFailure == "" ? "Loading HUD page…" : hudBrowserFailure;
        if (face.Child != content)
        {
            face.Child = null;
            if (content == tab && tab != null && webHost.Child == tab) webHost.Child = null;
            if (content == hudBrowser && hudBrowser != null && hudBrowserParking.Child == hudBrowser) hudBrowserParking.Child = null;
            face.Child = content;
        }
        if (tab != null && face.Child != tab && webHost.Child != tab) webHost.Child = tab;
        if (hudBrowser != null && hudBrowser.Parent == null) hudBrowserParking.Child = hudBrowser;
    }
}
