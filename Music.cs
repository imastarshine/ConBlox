using System.Windows.Automation;

partial class Shell
{
    readonly Image album = new() { Stretch = Stretch.UniformToFill }, hudAlbum = new() { Stretch = Stretch.UniformToFill };
    readonly TextBlock songTitle = T("", 20, Ink, true), songArtist = T("", 14, Dim), songSource = T("", 12, Mint, true);
    readonly TextBlock musicHint = T("", 12, Dim), songTime = T("", 12, Dim);
    readonly ProgressBar songProgress = new() { Height = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 12, 0), Foreground = B(Mint) };
    Button previousTrack = null!, toggleTrack = null!, nextTrack = null!;
    Grid hudCover = null!;
    Track track = Track.Empty;
    ISystemPlayer? player;
    bool readingTrack, sendingKey;
    long nextRead, hintUntil;
    static readonly Regex mediaFields = new(@"\{(song|artist|source|playback)\}");
    static readonly Regex liveFields = new(@"\{(song|artist|source|playback|guide|tip)\}");
    string LiveFields(string template) => liveFields.Replace(template, m => m.Groups[1].Value switch
    {
        "song" => track.Title, "artist" => track.Artist, "source" => track.Source, "playback" => track.Status,
        "guide" => activeGuide?.Title ?? "Game guides", "tip" => guideTip, _ => m.Value
    });

    static Grid CoverBox(Image image, double size)
    {
        var grid = new Grid { Width = size, Height = size, ClipToBounds = true, VerticalAlignment = VerticalAlignment.Center, Background = B(Selected) };
        var note = Glyph("\uE8D6", 32, Mint);
        grid.Children.Add(new Viewbox { Child = note, Margin = new(4), MaxHeight = 38 });
        grid.Children.Add(image);
        void Round() => grid.Clip = new RectangleGeometry(new Rect(0, 0, grid.Width, grid.Height), 6, 6);
        grid.SizeChanged += (_, _) => Round();
        return grid;
    }

    FrameworkElement MusicPage()
    {
        var art = CoverBox(album, 88); art.Margin = new(0, 0, 16, 0);
        foreach (var label in new[] { songTitle, songArtist, songSource, musicHint })
        {
            label.TextWrapping = TextWrapping.NoWrap; label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.Margin = new(0, 1, 0, 1);
        }
        var hero = Lanes((art, -1), (Col(songSource, songTitle, songArtist), 0));
        hero.Margin = new(0, 0, 0, 6);
        var timeline = Lanes((songProgress, 0), (songTime, -1)); timeline.Height = 22;
        Button KeyButton(string icon, string label, MediaKey key)
        {
            var b = IconButton(icon, label, () => _ = MusicCommand(key, track.AppId), 19);
            b.Width = 48; b.Height = 38;
            return b;
        }
        previousTrack = KeyButton("\uE892", "Previous track", MediaKey.Previous);
        toggleTrack = KeyButton("\uE768", "Play", MediaKey.PlayPause);
        toggleTrack.Background = B(Selected);
        nextTrack = KeyButton("\uE893", "Next track", MediaKey.Next);
        var buttons = Row(previousTrack, toggleTrack, nextTrack);
        buttons.HorizontalAlignment = HorizontalAlignment.Center;
        var retry = IconButton("\uE72C", "Refresh Windows media", () => { nextRead = 0; hintUntil = 0; SyncMusic(); });
        var keys = IconButton("\uE765", "Music shortcuts", () =>
        {
            Select(pages[^1]);
            var tabs = (WrapPanel)((DockPanel)pages[^1].View).Children[0];
            tabs.Children.OfType<Button>().Single(b => Equals(b.Content, "Keybinds")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            shortcutFilter.Text = "Music";
            Dispatcher.InvokeAsync(() => { shortcutFilter.Focus(); shortcutFilter.SelectAll(); }, DispatcherPriority.Loaded);
        });
        musicHint.TextAlignment = TextAlignment.Center;
        var content = Col(hero, timeline, Lanes((keys, -1), (buttons, 0), (retry, -1)), musicHint);
        content.Margin = new(4, 4, 4, 0);
        var view = Scroll(content); view.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        view.IsVisibleChanged += (_, _) => { if (!testing && view.IsVisible) SyncMusic(); };
        ShowTrack(Track.Empty);
        return view;
    }

    void BuildMusicHud(Tile t)
    {
        t.Face.Child = null;
        hudCover = CoverBox(hudAlbum, 64);
        hudCover.Margin = new(0, 0, 10, 0);
        t.Face.Child = Lanes((hudCover, -1), (t.Label, 0));
        t.Host.SizeChanged += (_, _) => SizeMusicCover(t);
    }

    void SizeMusicCover(Tile t)
    {
        double size = Math.Min(160, Math.Min(t.Host.Width / 3, t.Host.Height - 2 * t.Spec.Pad));
        hudCover.Visibility = size >= 24 && t.Host.Width >= 115 ? Visibility.Visible : Visibility.Collapsed;
        hudCover.Height = hudCover.Width = Math.Max(0, size);
    }

    void ShowTrack(Track value)
    {
        track = value;
        songTitle.ToolTip = songTitle.Text = value.Title;
        songArtist.ToolTip = songArtist.Text = value == Track.Empty ? "Start playback in a Windows media app." :
            value == Track.Unavailable ? "Check Windows media access or retry." : value.Artist;
        songSource.Text = value.Source + "   ·   " + value.Status;
        songSource.ToolTip = value.AppId.Length == 0 ? value.Source : value.AppId;
        album.Source = hudAlbum.Source = value.Art;
        previousTrack.IsEnabled = value.Previous && !sendingKey;
        toggleTrack.IsEnabled = value.Toggle && !sendingKey;
        nextTrack.IsEnabled = value.Next && !sendingKey;
        bool playing = value.Status == "Playing";
        toggleTrack.Content = Glyph(playing ? "\uE769" : "\uE768", 19, Mint);
        toggleTrack.ToolTip = playing ? "Pause" : "Play";
        AutomationProperties.SetName(toggleTrack, (string)toggleTrack.ToolTip);
        UpdateSongTime();
    }

    void UpdateSongTime()
    {
        static string Stamp(double seconds) => $"{(int)(seconds / 60)}:{(int)(seconds % 60):00}";
        bool timeline = track.Duration > 0;
        songProgress.Visibility = songTime.Visibility = timeline ? Visibility.Visible : Visibility.Hidden;
        if (timeline)
        {
            double elapsed = track.Elapsed;
            songProgress.Value = 100 * elapsed / track.Duration;
            songTime.Text = Stamp(elapsed) + " / " + Stamp(track.Duration);
        }
        if (Environment.TickCount64 >= hintUntil)
            musicHint.Text = track.AppId.Length > 0 && !(track.Next || track.Previous) ? "Track switching unavailable in this player." :
                track.AppId.Length > 0 ? "Use the keyboard icon to set in-game shortcuts." : "";
        musicHint.ToolTip = musicHint.Text;
    }

    void StopMusic()
    {
        player?.Dispose(); player = null;
        nextRead = 0; hintUntil = 0;
        ShowTrack(Track.Empty);
    }

    // Driven by the shared 250 ms HUD heartbeat. WinRT events only mark the snapshot dirty.
    void SyncMusic()
    {
        if (quitting || tiles.Count <= MusicIndex) return;
        bool needed = pages[MusicIndex].View.IsVisible ||
            tiles.Any(t => t.Host.IsVisible && (t == tiles[MusicIndex] || mediaFields.IsMatch(t.Spec.Text)));
        if (!needed)
        {
            if (player != null && !sendingKey) StopMusic();
            return;
        }
        UpdateSongTime();
        player ??= new SystemPlayer();
        if (!readingTrack && !sendingKey && (player.Changed || Environment.TickCount64 >= nextRead)) _ = ReadTrack(player);
    }

    async Task ReadTrack(ISystemPlayer source)
    {
        readingTrack = true;
        try
        {
            Track value;
            try { value = await source.Read(); }
            catch { value = Track.Unavailable; }
            if (quitting || player != source) return;
            nextRead = Environment.TickCount64 + (value == Track.Unavailable ? 4000 : 15000);
            ShowTrack(value);
        }
        finally { readingTrack = false; }
    }

    async Task MusicCommand(MediaKey key, string? expectedApp = null)
    {
        if (quitting || sendingKey) return;
        var source = player ??= new SystemPlayer();
        sendingKey = true;
        ShowTrack(track);
        bool sent;
        try { sent = await source.Send(key, expectedApp); }
        catch { sent = false; }
        finally { sendingKey = false; }
        if (quitting || source != player) return;
        nextRead = 0;
        hintUntil = sent ? 0 : Environment.TickCount64 + 4000;
        musicHint.Text = sent ? "" : "Windows could not send this command to the player.";
        ShowTrack(track);
        if (!testing) SyncMusic();
    }
}
