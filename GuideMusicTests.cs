using System.Windows.Media.Imaging;

partial class Shell
{
    sealed class TestPlayer(Track initial) : ISystemPlayer
    {
        public Track Current = initial;
        public List<MediaKey> Sent = new();
        public bool Changed => true;
        public bool Closed;
        public Task<Track> Read() => Task.FromResult(Current);
        public Task<bool> Send(MediaKey key, string? expectedApp)
        {
            if (expectedApp != null && Current.AppId != expectedApp) return Task.FromResult(false);
            Sent.Add(key);
            return Task.FromResult(true);
        }
        public void Dispose() => Closed = true;
    }

    async Task TestGuidesAndMusic(Func<string, FrameworkElement?, Task> preview)
    {
        static void Check(bool value, string message) { if (!value) throw new Exception("Guides / Music: " + message); }
        static void Reject(Action action)
        {
            try { action(); throw new Exception("Invalid guide was accepted"); }
            catch (InvalidDataException) { }
        }
        var g = pages[GuidesIndex]; var m = pages[MusicIndex];
        Check(Slot(pages[^2]) == 10 && Slot(pages[^1]) == 11 && Slot(pages[10]) == 12 &&
            pages.Select(Slot).Distinct().Count() == pages.Count, "legacy layout slots");
        Check(tiles.Count == HudCount && tiles[MusicIndex].Page == m && tiles[GuidesIndex].Page == g, "HUD ordering");
        var sample = GuideFile.Example();
        void Icon(DependencyObject container, string label) =>
            HudTestChildren<Button>(container).First(b => Equals(b.ToolTip, label)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(sample.Blocks[0].Preview?.IsFrozen == true && sample.PlaceId == 1537690962, "embedded example");
        var path = Path.Combine(Home, "sample.conblox.json");
        sample.Export(path);
        var copy = GuideFile.Open(path);
        Check(sample.Encode() == copy.Encode(), "asset round trip");
        var imagePath = Path.Combine(Home, "flowers.png");
        File.WriteAllBytes(imagePath, copy.Blocks[0].Image!);
        var imported = PageImage.FromDisk(imagePath);
        File.Delete(imagePath);
        Check(imported.Preview?.PixelWidth == 960 && imported.Image!.SequenceEqual(sample.Blocks[0].Image!), "image did not survive file removal");
        var russian = Path.Combine(AppContext.BaseDirectory, "docs", "bss.ru.conblox.json");
        if (File.Exists(russian))
        {
            var ru = GuideFile.Open(russian);
            Check(ru.Title.Contains("мёдом") && ru.Blocks[0].Preview != null && ru.PlaceId == sample.PlaceId, "Russian sample");
            EditGuide(ru, null); HudTestClick(g.View, "Preview"); HudTestClick(g.View, "Cancel");
        }
        Reject(() => GuideFile.Parse("null"));
        Reject(() => GuideFile.Parse("""{"version":1,"title":"bad","blocks":[{"kind":"script","text":"run"}]}"""));
        Reject(() => GuideFile.Parse("""{"version":1,"title":"bad","blocks":[{"kind":"image","text":"","image":"https://invalid/" }]}"""));
        Reject(() => GuideFile.Parse("""{"version":1,"title":"bad","blocks":[null]}"""));
        Reject(() => (sample with { Version = 2 }).Validate());
        Reject(() => (sample with { Blocks = [new("image", "", new byte[GuideFile.ImageLimit + 1])] }).Validate());
        Reject(() => (sample with { Blocks = [new("image", "", [1, 2, 3])] }).Validate());
        Reject(() => (sample with { Blocks = Enumerable.Repeat(new GuideBlock("tip", "t"), 41).ToList() }).Validate());
        long oldPlace = place, oldRoot = root;
        void Context(long p, long r = 0) { place = p; root = r; MatchGuide(); }
        Context(42); Check(activeGuide == null, "unrelated sample leaked");
        Context(42, sample.PlaceId); Check(activeGuide?.Title == sample.Title, "root place match");
        Context(sample.PlaceId);
        pages[0].Open = false;
        Select(g); UpdateLayout();
        var task = HudTestChildren<CheckBox>(g.View).First();
        task.IsChecked = true; task.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Check(TileText("{tip}").Contains("[1/4]"), "next task");
        Context(42); Context(sample.PlaceId);
        Check(guideChecks.Contains(2) && TileText("{guide}") == sample.Title, "checklist persistence");
        Check(activeGuide?.Encode() == sample.Encode(), "guide export included local progress");
        Icon(g.View, "Show this tip in the HUD");
        Context(42); Context(sample.PlaceId);
        Check(TileText("{tip}") == sample.Blocks[^1].Text, "manual HUD tip");
        Icon(g.View, "Resume automatic HUD tips");
        Check(TileText("{tip}").Contains("[1/4]"), "automatic HUD tip");
        await preview("game-guides", null);
        HudTestClick(g.View, "Customize");
        TextBox Input(string name) => HudTestChildren<TextBox>(g.View).First(t => Equals(t.ToolTip, name));
        Input("Guide title").Text = "План для улья";
        Context(42);
        Check(Input("Guide title").Text == "План для улья", "lost draft after game switch");
        HudTestClick(g.View, "Preview"); HudTestClick(g.View, "Back to edit");
        HudTestClick(g.View, "Save");
        Check(activeGuide?.Title == "План для улья" && guideChecks.Count == 0 && activeGuide.PlaceId == sample.PlaceId, "custom copy");
        Context(sample.PlaceId); Check(activeGuide?.Title == "План для улья", "matching user guide takes precedence");
        HudTestClick(g.View, "Edit"); Input("Guide title").Clear(); HudTestClick(g.View, "Save");
        Check(guideMessage.Text != "" && activeGuide?.Title == "План для улья", "invalid draft changed original");
        HudTestClick(g.View, "Cancel");
        HudTestClick(g.View, "+ New");
        Input("Guide title").Text = "Field notes"; Input("Place ID").Text = "42";
        Input("Tip").Text = "Look for {song} in the field.";
        HudTestClick(g.View, "+ Task"); Input("Task").Text = "Check your inventory";
        HudTestClick(g.View, "+ Heading"); Input("Heading").Text = "Before you leave";
        void MoveLastUp() => HudTestChildren<Button>(g.View).Last(b => Equals(b.ToolTip, "Move block up")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        MoveLastUp(); HudTestChildren<ScrollViewer>(g.View).First().ScrollToHome(); await preview("guide-editor", null);
        HudTestClick(g.View, "Save");
        Context(42);
        Check(activeGuide?.Blocks[1].Kind == "heading" && TileText("{tip}").Contains("inventory"), "add and move blocks");
        task = HudTestChildren<CheckBox>(g.View).First();
        task.IsChecked = true; task.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
        Check(TileText("{tip}").Contains("{song}"), "guide interpreted as template");
        HudTestClick(g.View, "Edit"); MoveLastUp(); HudTestClick(g.View, "Save");
        Check(guideChecks.SetEquals([1]), "checklist progress after reordering");
        Context(sample.PlaceId); ChooseGuide(beeGuide, true);

        Select(m);
        Check(!toggleTrack.IsEnabled && !nextTrack.IsEnabled && album.Source == null, "empty session controls");
        var art = new CroppedBitmap(sample.Blocks[0].Preview, new Int32Rect(384, 0, 216, 216)); art.Freeze();
        var demo = new Track("Meadow at Dawn", "North Orchard", "Demo player", "Playing", "demo.exe", art,
            true, true, true, 75, 186, 1, Environment.TickCount64);
        var fake = new TestPlayer(demo);
        player = fake; SyncMusic(); UpdateLayout();
        Check(songTitle.Text == demo.Title && songArtist.Text == demo.Artist && songSource.Text.Contains(demo.Source) &&
            album.Source == art && hudAlbum.Source == art && toggleTrack.IsEnabled && songProgress.Value > 40, "system media display");
        Check(SystemPlayer.AppName("Music.exe") == "Music" && SystemPlayer.AppName(@"C:\Apps\example.exe") == "example", "source name");
        Check(TileText("{song}|{artist}|{source}|{playback}") == "Meadow at Dawn|North Orchard|Demo player|Playing", "media fields");
        await preview("music", null);
        Icon(m.View, "Music shortcuts");
        await preview("music-keybinds", null);
        Check(shortcutFilter.IsVisible && bindingRows.Children.OfType<FrameworkElement>().Count(c => c.IsVisible) == 4,
            "shortcut settings must show transport keys and Open Music");
        shortcutFilter.Clear(); pages[^1].Open = false;
        g.Pos = g.Pos with { W = 405, H = 340 }; m.Pos = m.Pos with { W = 306, H = 218 };
        ArrangePanels(); SyncPins(); await preview("guide-music-small", null);
        foreach (var b in new[] { previousTrack, toggleTrack, nextTrack }) b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(fake.Sent.SequenceEqual([MediaKey.Previous, MediaKey.PlayPause, MediaKey.Next]), "transport buttons");
        commands.Single(c => c.Name == "Music · Next track").Run();
        Check(fake.Sent.Count == 4 && fake.Sent[^1] == MediaKey.Next, "transport shortcut");
        OpenHud(m); OpenHud(g); RefreshHudText(); UpdateLayout();
        Check(tiles[MusicIndex].Label.Text.Contains(demo.Source) && tiles[GuidesIndex].Label.Text.Contains("[1/4]") && hudCover.IsVisible, "pinned media and guide");
        await preview("guide-music-hud", null);
        FinishHud(true);
        g.Pinned = m.Pinned = false; LoadLayout();
        Check(g.Pinned && m.Pinned, "guide and music pins did not survive reload");
        OpenHud(null); RemoveHudTile(tiles[MusicIndex]); RemoveHudTile(tiles[GuidesIndex]); FinishHud(true);
        fake.Current = demo with { AppId = "other", Source = "Browser", Title = "Episode {artist}", Status = "Paused", Next = false, Art = null };
        await MusicCommand(MediaKey.Next, demo.AppId);
        Check(fake.Sent.Count == 4 && musicHint.Text != "", "command sent to unexpected session");
        await ReadTrack(fake);
        Check(!nextTrack.IsEnabled && album.Source == null && hudAlbum.Source == null && (string)toggleTrack.ToolTip == "Play" &&
            TileText("{song}") == "Episode {artist}" && songSource.Text.Contains("Browser"), "source change or missing thumbnail");
        m.Open = false; SyncPins(); UpdateLayout(); SyncMusic();
        Check(fake.Closed && track == Track.Empty && player == null, "media teardown when hidden");
        Context(oldPlace, oldRoot);
        g.Open = m.Open = false; SyncPins();
    }
}
