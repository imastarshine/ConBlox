using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

partial class Shell
{
    static IEnumerable<T> HudTestChildren<T>(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is T match) yield return match;
            foreach (var nested in HudTestChildren<T>(child)) yield return nested;
        }
    }
    static void HudTestClick(DependencyObject root, string caption) => HudTestChildren<Button>(root).First(b => Equals(b.Content, caption)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    TextBox HudTestUrl() => HudTestChildren<TextBox>(popup).First(b => Equals(b.ToolTip, "HUD page URL"));
    void TestBrowserHudProperties()
    {
        void Check(bool value, string message) { if (!value) throw new Exception("Browser HUD: " + message); }
        Check(TryHudUrl("example.com/watch?a=1", out var normalized) && normalized == "https://example.com/watch?a=1", "bare URL normalization");
        Check(TryHudUrl("", out var empty) && empty == "", "follow active tab");
        foreach (var invalid in new[] { "javascript:alert(1)", "file:///C:/Windows/win.ini", "https://user:password@example.com", "https://", "https://example.com/\nscript" })
            Check(!TryHudUrl(invalid, out _), "invalid URL accepted");
        var old = SnapshotNow(); var browser = tiles[5]; long oldLayout = layoutId;
        bool priorPause = hudBrowserNavigationPaused; hudBrowserNavigationPaused = true;
        string globalKey = HudKey(browser, 0), gameKey = HudKey(browser, 919191), priorGlobal = Get(globalKey), priorGame = Get(gameKey);
        try
        {
            layoutId = 0; OpenHud(pages[5]); HudProperties(browser); HudTestUrl().Text = "example.com/first";
            HudTestClick(popup, "Apply"); Check(browser.Spec.Url == "https://example.com/first", "Apply did not keep URL");
            FinishHud(true); LoadLayout(); Check(browser.Spec.Url == "https://example.com/first", "URL not persisted");
            layoutId = 919191; LoadLayout(); Check(browser.Spec.Url == "https://example.com/first", "global URL default not inherited");
            OpenHud(pages[5]); HudProperties(browser); HudTestUrl().Text = "https://example.org/game";
            HudTestClick(hudBar, "Save to menu"); LoadLayout(); Check(browser.Spec.Url == "https://example.org/game", "Done did not commit URL draft");
            layoutId = 0; LoadLayout(); Check(browser.Spec.Url == "https://example.com/first", "game URL changed global default");
            OpenHud(pages[5]); HudProperties(browser); HudTestUrl().Text = "https://example.com/preview";
            HudTestClick(popup, "Open page"); Check(browser.Spec.Url.EndsWith("/preview"), "page preview not applied");
            HudTestClick(popup, "Cancel"); Check(browser.Spec.Url.EndsWith("/first"), "panel Cancel did not restore URL");
            HudProperties(browser); HudTestUrl().Text = "https://example.com/second"; HudTestClick(popup, "Apply");
            UndoHud(false); Check(browser.Spec.Url.EndsWith("/first"), "undo lost URL");
            UndoHud(true); Check(browser.Spec.Url.EndsWith("/second"), "redo lost URL");
            HudTestClick(hudBar, "Cancel"); Check(browser.Spec.Url.EndsWith("/first"), "HUD Cancel did not restore URL");
            OpenHud(pages[5]); HudProperties(browser); HudTestUrl().Text = "javascript:alert(1)";
            HudTestClick(hudBar, "Done  (Save & exit)"); Check(designing && propertiesTarget == browser && browser.Spec.Url.EndsWith("/first"), "invalid URL saved or closed editor");
            HudTestClick(popup, "Cancel"); HudProperties(browser); HudTestUrl().Text = ""; HudTestClick(popup, "Apply");
            Check(browser.Spec.Url == "", "empty URL did not restore active-tab mode"); FinishHud(false);
            var legacy = JsonSerializer.Deserialize<HudSpec>("{\"X\":0,\"Y\":0,\"W\":480,\"H\":310,\"Text\":\"\"}");
            Check(legacy?.Url == "", "older layouts did not keep active-tab mode");
        }
        finally
        {
            if (designing) FinishHud(false); ClosePopup(); Put(globalKey, priorGlobal); Put(gameKey, priorGame);
            layoutId = oldLayout; RestoreSnapshot(old); hudBrowserNavigationPaused = priorPause;
        }
    }
    async Task TestBrowserHudNavigation()
    {
        void Check(bool value, string message) { if (!value) throw new Exception("Browser HUD WebView: " + message); }
        async Task Wait(Func<bool> ready, string message)
        {
            for (int i = 0; i < 100 && !ready(); i++) await Task.Delay(100);
            Check(ready(), message + " " + hudBrowserFailure);
        }
        using var stop = new CancellationTokenSource(); var listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
        string home = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/";
        var serving = Task.Run(async () =>
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    using var client = await listener.AcceptTcpClientAsync(stop.Token); using var stream = client.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                    string request = await reader.ReadLineAsync(stop.Token) ?? ""; string? line;
                    do { line = await reader.ReadLineAsync(stop.Token); } while (!string.IsNullOrEmpty(line));
                    string path = request.Split(' ').ElementAtOrDefault(1)?.Trim('/') ?? "";
                    byte[] content = Encoding.UTF8.GetBytes("<!doctype html><title>" + WebUtility.HtmlEncode(path) + "</title><body>Browser HUD test: " + WebUtility.HtmlEncode(path) + "</body>");
                    byte[] headers = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: " + content.Length + "\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(headers, stop.Token); await stream.WriteAsync(content, stop.Token);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or SocketException or IOException) { }
        });
        var original = SnapshotNow(); var priorTabs = tabs.ToArray(); var browser = tiles[5];
        try
        {
            NewTab(home + "normal"); var normal = tab!;
            await Wait(() => normal.CoreWebView2?.DocumentTitle == "normal", "normal tab not loaded");
            browser.Spec = browser.Spec with { Url = home + "first" }; OpenHud(pages[5]); SyncHud();
            await Wait(() => hudBrowser?.CoreWebView2?.DocumentTitle == "first", "fixed HUD page not loaded");
            Check(tiles[5].Face.Child == hudBrowser && normal.CoreWebView2.Source == home + "normal", "HUD reused normal tab");
            NewTab(home + "other"); await Wait(() => tab?.CoreWebView2?.DocumentTitle == "other", "other tab not loaded"); SyncHud();
            Check(hudBrowser!.CoreWebView2.Source == home + "first" && tiles[5].Face.Child == hudBrowser, "tab switching changed fixed HUD");
            HudProperties(browser); HudTestUrl().Text = home + "second"; HudTestClick(popup, "Apply");
            await Wait(() => hudBrowser.CoreWebView2.DocumentTitle == "second", "edited page not loaded");
            HudProperties(browser); HudTestUrl().Text = home + "preview"; HudTestClick(popup, "Open page");
            await Wait(() => hudBrowser.CoreWebView2.DocumentTitle == "preview", "preview page not loaded");
            HudTestClick(popup, "Cancel"); await Wait(() => hudBrowser.CoreWebView2.DocumentTitle == "second", "Cancel did not restore rendered page");
            foreach (var view in tabs.ToArray()) CloseTab(view);
            Check(pages[5].Pinned && tiles[5].Face.Child == hudBrowser, "closing normal tabs unpinned fixed HUD");
            Check(!hudBrowser.IsHitTestVisible, "HUD page intercepts game input");
        }
        finally
        {
            if (designing) FinishHud(false); ClosePopup(); RestoreSnapshot(original);
            foreach (var view in tabs.Except(priorTabs).ToArray()) CloseTab(view);
            stop.Cancel(); listener.Stop(); await serving;
        }
    }
}
