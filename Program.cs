using System.Windows.Media.Imaging;
partial class Shell
{
    public async Task Smoke()
    {
        async Task Preview(string name, FrameworkElement? element = null)
        {
            await Task.Delay(150); var capture = element ?? this; capture.UpdateLayout();
            var view = new RenderTargetBitmap((int)capture.ActualWidth, (int)capture.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            view.Render(capture); var image = new PngBitmapEncoder(); image.Frames.Add(BitmapFrame.Create(view));
            using var stream = File.Create(name + ".png"); image.Save(stream);
        }
        IsHitTestVisible = false; Restore(); await Preview("home");
        Select(pages[0]);
        detection.IsChecked = true; detection.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Check(logs && !pages[^1].Open, "inline detection"); await Preview("detection"); pages[0].Open = false;
        detection.IsChecked = false; detection.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Check(!logs, "disable detection");
        TestTimerHud();
        TestBrowserHudProperties();
        TestHudRemoval();
        await TestGuidesAndMusic(Preview);
        Check(WindowStyle == WindowStyle.None && !ShowInTaskbar && AllowsTransparency, "overlay shell");
        Check(veil.Background is SolidColorBrush shade && shade.Color.A is > 0 and < 255, "alpha");
        void Check(bool ok, string s) { if (!ok) throw new Exception(s); }
        Check(PlayerLog.Parse("[FLog::GameJoinLoadTime] Report game_join_loadtime: placeid:123, join_time:1.75, universeid:456,") == (123L, 456L, 1.75), "log");
        Check(PlayerLog.Parse("[DFLog::NetworkClient] Client:Disconnect")?.place == 0, "disconnect");
        Check(Metrics.Frame("x,1.23", 1, out double v) && v == 1.23, "csv");
        string tmp = Path.Combine(Home, "settings.xml");
        var src = BasicSettings.FileName;
        if (File.Exists(src))
        {
            File.Copy(src, tmp); var initial = File.ReadAllBytes(tmp);
            var xml = BasicSettings.Fields(BasicSettings.Open(tmp));
            Check(xml.ContainsKey("FramerateCap"), "xml fields");
            var backup = BasicSettings.Write(tmp, new() { ["FramerateCap"] = "120", ["MasterVolume"] = "0,25" });
            var changed = BasicSettings.Fields(BasicSettings.Open(tmp));
            Check(changed["FramerateCap"].Value == "120" && changed["MasterVolume"].Value == "0.25", "xml edit");
            BasicSettings.Write(tmp, new(), backup); Check(File.ReadAllBytes(tmp).SequenceEqual(initial), "xml restore");
            try { BasicSettings.Write(tmp, new() { ["MasterVolume"] = "9" }); throw new Exception("validation"); } catch (ArgumentException) { }
            foreach (var f in Directory.GetFiles(Home, "settings.xml*")) File.Delete(f);
        }
        Sample(456, 10); Check(History(456, 60).Count > 0, "db");
        note.AppendText("Test"); SaveNotes(); LoadNotes(); Check(new TextRange(note.Document.ContentStart, note.Document.ContentEnd).Text.Contains("Test"), "notes");
        Split(); PauseRun(); PauseRun(); Split(); Check(splits.Count == 1, "race");
        foreach (var p in pages.Where(p => p != pages[5])) { Select(p); UpdateLayout(); p.Open = false; }
        var mock = new Window { Width = 820, Height = 540, ShowInTaskbar = false, Title = "ConBlox Test" };
        mock.Show(); target = Native.Handle(mock); Select(pages[4]); Toggle(pages[4]); SyncPins(); await Task.Delay(150);
        OpenHud(pages[4]); Position(tiles[4], 17, 25, 389, 28, false); UpdateLayout();
        IsHitTestVisible = true;
        var handles = tiles[4].Handles; var width = handles.ActualWidth; var height = handles.ActualHeight;
        foreach (double xx in new[] { 1, width / 2, width - 1 }) foreach (double yy in new[] { 1, height / 2, height - 1 })
        {
            var hit = handles.InputHitTest(new Point(xx, yy)) as DependencyObject;
            while (hit != null && hit is not System.Windows.Controls.Primitives.Thumb) hit = VisualTreeHelper.GetParent(hit);
            Check(hit != null, "missing HUD drag target " + xx + " " + yy);
        }
        IsHitTestVisible = false;
        var tilePosition = tiles[4].Host.TranslatePoint(new Point(), stage);
        FinishHud(true); Collapse(); await Task.Delay(150); SyncPins(target);
        var h = Native.Handle(this); Check(IsVisible && tiles[4].Host.IsVisible && !pages[4].Frame.IsVisible && !chrome.IsVisible, "pin visibility");
        Check(tiles[4].Host.ActualWidth == 389 && tiles[4].Host.ActualHeight == 28 && tiles[4].Host.TranslatePoint(new Point(), stage) == tilePosition, "HUD bounds");
        Check((Native.GetWindowLongW(h, -20) & 0x80) != 0, "tool window");
        Check((Native.GetWindowLongW(h, -20) & 0x20) != 0, "click-through");
        Check(stage.Background == Brushes.Transparent && !pages[4].Handle.IsVisible, "game mode");
        Native.GetClientRect(h, out var before); Native.ClientToScreen(h, ref before);
        mock.Left += 42; SyncPins(target); Native.GetClientRect(h, out var after); Native.ClientToScreen(h, ref after);
        Check(after.X != before.X, "follow"); SyncPins(0); Check(!IsVisible, "alt-tab"); SyncPins(target);
        mock.WindowState = WindowState.Minimized; SyncPins(target); Check(!IsVisible, "minimize");
        target = 0; mock.Close(); Width = 1280; Height = 740; Restore(); Toggle(pages[4]); pages[4].Open = false;
        Check((Native.GetWindowLongW(h, -20) & 0x20) == 0, "interactive");
        if (Environment.GetCommandLineArgs().Contains("--online"))
        {
            gameInput.Text = "2753915549"; Switch(2753915549, 0);
            for (int i = 0; i < 180 && refreshing; i++) await Task.Delay(200);
            Check(root > 0 && online != "—", notice.Text);
            Select(pages[1]);
            Button FindButton(DependencyObject o, string label)
            {
                if (o is Button b && b.Content?.ToString() == label) return b;
                foreach (var child in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>())
                {
                    var m = FindButton(child, label); if (m != null) return m;
                }
                return null!;
            }
            FindButton(pages[1].View, "Search").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Select(pages[2]); FindButton(pages[2].View, "Load").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Select(pages[5]); for (int i = 0; i < 120 && (tab?.CoreWebView2 == null || servers.Count == 0 || badges.Count == 0); i++) await Task.Delay(200);
            Check(tab?.CoreWebView2 != null, "WebView: " + webState.Text);
            Check(servers.Count > 0, "server: " + serverStatus.Text);
            Check(badges.Count > 0, "badge: " + rewardStatus.Text);
            var first = tab!;
            NewTab(HomeUrl);
            for (int i = 0; i < 60 && tab?.CoreWebView2?.DocumentTitle?.Length is null or 0; i++) await Task.Delay(150);
            await Task.Delay(3400); await Preview("browser");
            Check(Math.Abs(pages[5].Frame.ActualWidth - webHost.ActualWidth - 2) < 2, "browser width");
            ActivateTab(first); ActivateTab(tabs[1]); CloseTab(tab!); Check(tab == first && tabs.Count == 1, "close active tab");
            OpenHud(pages[5]); await Task.Delay(250); Check(tiles[5].Face.Child == tab, "browser HUD"); FinishHud(false); Check(webHost.Child == tab, "browser restore");
            await TestBrowserHudNavigation();
            allowSync = true; usePlayerSession = false;
            var user = await AccountGet("https://users.roblox.com/v1/users/1");
            Check(user.N("id") == 1, "browser read");
            try { await AccountGet(IdentityUrl); throw new Exception("Test profile unexpectedly signed in"); }
            catch (Exception e) when (e.Message.Contains("Sign in") || e.Message.Contains("denied") || e.Message.Contains("Rate limited")) { }
            allowSync = false;
            if (Environment.GetCommandLineArgs().Contains("--player-online"))
            {
                try
                {
                    playerSession.Load();
                    var playerIdentity = await playerSession.Fetch(IdentityUrl);
                    var manager = accountView.CoreWebView2.CookieManager;
                    playerSession.ApplyToBrowser(manager); playerCookieInBrowser = true;
                    var cookies = await manager.GetCookiesAsync("https://www.roblox.com/");
                    Check(cookies.Any(c => c.Name == ".ROBLOSECURITY" && c.IsSession && c.IsSecure && c.IsHttpOnly), "Player browser cookie properties");
                    allowSync = true; InvalidateAccount(IdentityUrl);
                    var browserIdentity = await AccountGet(IdentityUrl);
                    Check(playerIdentity.N("id") > 0 && browserIdentity.N("id") == playerIdentity.N("id"), "Player / Browser session mismatch");
                }
                finally { allowSync = false; RemovePlayerBrowserSession(); playerSession.Clear(); ApiData.Invalidate("account:"); }
            }
        }
        metrics.Computer(); await Task.Delay(150); metrics.Computer();
        Check(metrics.RAM != "—" && metrics.CPU != "—", "Windows counters");
        foreach (var p in pages) p.Open = false;
        Select(pages[4]); RenderHud(); await Task.Delay(350); RenderHud(); await Preview("performance"); pages[4].Maximized = true; ArrangePanels(); RenderHud(); await Preview("hud"); pages[4].Open = false;
        OpenHud(pages[4]); tiles[4].Spec = tiles[4].Default; LayoutHud(); pages[0].Pinned = pages[8].Pinned = pages[2].Pinned = true; SyncHud(); RefreshHudText(); await Preview("layout");
        HudProperties(tiles[4]); await Preview("edit-hud"); ClosePopup(); FinishHud(false);
        OpenHud(pages[5]); HudProperties(tiles[5]); HudTestUrl().Text = "https://www.roblox.com/home"; await Preview("browser-hud-settings"); ClosePopup(); FinishHud(false);
        OpenHud(pages[9]); Position(tiles[9], 14, 69, 260, 27, false); HudProperties(tiles[9]); MoveProperties(740, 50); await Preview("timer-hud"); ClosePopup(); FinishHud(false);
        Palette(); await Preview("commands"); ClosePopup(); Select(pages[3]); await Preview("account"); pages[3].Open = false;
        signedId = 999; rosterKnown = presenceFresh = true;
        if (Environment.GetCommandLineArgs().Contains("--online"))
        {
            var sampleAvatars = await Api.Fetch("thumbnails.roblox.com/v1/users/avatar-headshot?userIds=1&size=100x100&format=Png");
            var sampleAvatar = sampleAvatars.GetProperty("data")[0].S("imageUrl");
            if (Uri.TryCreate(sampleAvatar, UriKind.Absolute, out var avatarUri) && avatarUri.Scheme == "https" && avatarUri.Host.EndsWith(".rbxcdn.com")) friendImages[1] = sampleAvatar;
        }
        people.AddRange(new[] { (1L, "alex", "Alex"), (2L, "sky", "Sky"), (3L, "nova", "Nova"), (4L, "river", "River") });
        friendPresence = new() { [1] = new(1, 2, "Blox Fruits", 1, 1, 1), [2] = new(2, 1, "", 0, 0, 0), [3] = new(3, 0, "", 0, 0, 0), [4] = new(4, 3, "", 0, 0, 0) };
        friendsInfo.Text = "4 friends · 3 online · preview"; DrawFriends(); Select(pages[10]); await Preview("friends");
        if (friendPortraits.Count > 0)
        {
            var portrait = friendPortraits.Values.First();
            for (int i = 0; i < 50 && portrait.IsDownloading; i++) await Task.Delay(100);
            Check(portrait.PixelWidth > 0, "friend avatar download");
        }
        Check(peopleRows.Children.Count == 4, "friends list"); friendMode.SelectedIndex = 3;
        Check(peopleRows.Children.Count == 1, "in-game friends filter"); friendMode.SelectedIndex = 0;
        friendFilter.Text = "nova"; Check(peopleRows.Children.Count == 1, "friend search"); friendFilter.Text = "";
        notificationQueue.Clear(); toastCancellation?.Cancel(); await Task.Delay(30);
        Notify("Friends", "Started playing Blox Fruits", "Alex", 1); await Preview("friend-notification", notificationWindow);
        Check(notificationWindow.IsVisible && toast.Visibility == Visibility.Visible && !toast.IsHitTestVisible && !notificationWindow.ShowInTaskbar, "friend toast window");
        Check(notificationWindow.ActualWidth == 320 && notificationWindow.ActualHeight <= 80 && Native.GetForegroundWindow() != Native.Handle(notificationWindow), "toast size or focus");
        Collapse(); await Task.Delay(50);
        Check(!IsVisible && notificationWindow.IsVisible, "closing the overlay hid the notification");
        Check((Native.GetWindowLongW(Native.Handle(notificationWindow), -20) & 0x08000028) == 0x08000028, "toast must stay on top without activation or input interception");
        Restore();
        var previousCorner = Read("notificationCorner", "Bottom right");
        Save("notificationCorner", "Top left"); PositionNotification(); Native.GetClientRect(Native.Handle(notificationWindow), out var popupBounds); Native.ClientToScreen(Native.Handle(notificationWindow), ref popupBounds);
        var popupArea = DesktopNotificationArea(); Check(popupBounds.X >= popupArea.X && popupBounds.X < popupArea.X + 40 && popupBounds.Y >= popupArea.Y && popupBounds.Y < popupArea.Y + 40, "toast corner position");
        Save("notificationCorner", previousCorner); PositionNotification();
        if (friendImages.TryGetValue(1, out var portraitUrl))
        {
            var avatar = (Border)((Grid)toast.Child).Children[0];
            Check(avatar.Child is Image img && ReferenceEquals(img.Source, friendPortraits[portraitUrl]), "toast did not reuse the friend avatar");
        }
        ClearFriends(); signedId = 0; pages[10].Open = false;
        Select(pages[8]); await Preview("speedrun"); pages[8].Open = false;
        while (race.IsRunning) Split(); Check(record.Length == 0 && Read(runKey, Array.Empty<long>()).Length == stages.Length, "personal best");
        Check(messages.Count > 0, "notification"); ShowInbox(); await Preview("notifications"); ClosePopup(); toast.Visibility = Visibility.Collapsed;
        var background = new DrawingVisual();
        using (var dc = background.RenderOpen())
        {
            dc.DrawRectangle(B(Card), null, new Rect(0, 0, 1280, 740));
        }
        var bitmap = new RenderTargetBitmap(1280, 740, 96, 96, PixelFormats.Pbgra32); bitmap.Render(background);
        var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bitmap));
        var file = Path.Combine(Home, "sample.png"); using (var save = File.Create(file)) png.Save(save);
        LoadPicture(file, true); Check(wallpaper.Source != null && File.Exists(wallPath), "wallpaper");
        headline[0].Text = "Test {place}"; SyncPins(); Check(titleText.Text == "Test " + place, "labels"); headline[0].Text = "{game}"; SyncPins();
        Select(pages[9]); Check(pages[9].Frame.Opacity == 1, "contrast"); await Preview("timers"); pages[9].Open = false;
        Select(pages[^1]); await Preview("appearance");
        var settingsTabs = (WrapPanel)((DockPanel)pages[^1].View).Children[0];
        ((Button)settingsTabs.Children[1]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Preview("header"); ((Button)settingsTabs.Children[3]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Preview("bindings");
        ((Button)settingsTabs.Children[5]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Preview("updates");
        Check(Get("headline0") == "{game}", "saved header");
        wallpaper.Source = null; LoadPicture(wallPath, false); Check(wallpaper.Source != null, "reload wallpaper");
        pages[^1].Open = false;
        Select(pages[^2]); await Preview("editor-preview");
        Width = 800; Height = 585; await Preview("narrow"); Width = 1280; Height = 740;
        pages[^2].Open = false;
        Select(pages[0]); Select(pages[6]); note.Document.Blocks.Clear();
        await Preview("preview");
    }
}
class Program
{
    public static string Version => typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "0.8.0";
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--apply-update") return UpdateInstaller.RunHelper(args[1]).GetAwaiter().GetResult();
        if (args.Contains("--media-test"))
        {
            try
            {
                using var media = new SystemPlayer();
                var sample = media.Read().GetAwaiter().GetResult();
                // Never include source names, track text, or artwork in diagnostics.
                File.WriteAllText("media-test.log", sample == Track.Empty ? "OK: Windows media manager, no current session." :
                    $"OK: current Windows session, source={sample.AppId != ""}, title={sample.Title != "Untitled media"}, artist={sample.Artist != ""}, art={sample.Art != null}, previous={sample.Previous}, play/pause={sample.Toggle}, next={sample.Next}.");
                return 0;
            }
            catch (Exception ex) { File.WriteAllText("media-test.log", $"FAILED: {ex.GetType().Name} 0x{ex.HResult:X8}"); return 1; }
        }
        if (args.Contains("--update-test"))
        {
            try { UpdateTests.Run(args.Contains("--online"), args.Contains("--helper")).GetAwaiter().GetResult(); File.WriteAllText("update-test.log", "OK: versions, access, redirects, checksums, archive paths, install and rollback."); return 0; }
            catch (Exception e) { File.WriteAllText("update-test.log", "FAILED: " + e.GetType().Name + ": " + e.Message); return 1; }
        }
        if (args.Contains("--data-test") || args.Contains("--check-player-session"))
        {
            bool dataTest = args.Contains("--data-test");
            string report = dataTest ? "data-test.log" : "session-check.log";
            try
            {
                if (dataTest) { DataLayerTests.Run().GetAwaiter().GetResult(); File.WriteAllText(report, "OK: cache, events, coalescing, invalidation, scheduler, presence transitions, pagination, Player session parser and DPAPI."); }
                else { int index = Array.IndexOf(args, "--check-player-session"); DataLayerTests.CheckPlayer(index + 1 < args.Length ? args[index + 1] : null).GetAwaiter().GetResult(); }
                return 0;
            }
            catch (Exception e) { File.WriteAllText(report, "FAILED: " + e.GetType().Name + ": " + e.Message); return 1; }
        }
        System.Globalization.CultureInfo.CurrentUICulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
        bool test = args.Contains("--test");
        try
        {
            using var mutex = new System.Threading.Mutex(true, test ? "ConBloxTest" : "ConBloxDesktop", out bool owner);
            using var reopen = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, test ? "ConBloxTestShow" : "ConBloxDesktopShow");
            if (!owner) { if (!test) reopen.Set(); return 0; }
            if (test) Home = Path.Combine(Path.GetTempPath(), "ConBlox-Test-" + Guid.NewGuid());
            Init();
            if (!test && args.Contains("--connect-player"))
            {
                Save("accountSource", "Player"); Save("accountSync", true); Save("intro6", true);
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
#pragma warning disable WPF0001
            app.ThemeMode = ThemeMode.System;
#pragma warning restore WPF0001
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("Theme.xaml", UriKind.Relative) });
            FollowWindows(); var shell = new Shell(test);
            if (!test) Timer(250, () => { if (reopen.WaitOne(0)) shell.Restore(); });
            bool ran = false, failed = false;
            if (test) shell.Loaded += async (_, _) =>
            {
                if (ran) return;
                ran = true;
                try { await shell.Smoke(); File.WriteAllText("test.log", "OK"); }
                catch (Exception e) { failed = true; File.WriteAllText("test.log", e.ToString()); }
                finally { shell.ExitApp(); }
            };
            app.MainWindow = shell; shell.StartOverlay();
            if (!test && args.Contains("--connect-player")) shell.Restore();
            if (!test && args.Contains("--updated")) shell.Restore();
            if (test) shell.Show();
            int result = app.Run();
            return failed ? 1 : result;
        }
        catch (Exception e) { if (test) File.WriteAllText("test.log", e.ToString()); else MessageBox.Show(e.Message, "ConBlox"); return 1; }
    }
}





