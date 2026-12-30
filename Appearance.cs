using Microsoft.Win32;
using System.Windows.Media.Imaging;
partial class Shell
{
    readonly Image wallpaper = new() { IsHitTestVisible = false, Stretch = Stretch.UniformToFill };
    readonly Border veil = new() { IsHitTestVisible = false };
    readonly TextBox[] headline ={
        Box(Get("headline0","{game}")),Box(Get("headline1","{time}")),Box(Get("headline2","{clock}"))
    };
    double imageOpacity = Math.Clamp(Read("wallOpacity", .85), 0, 1);
    int panelTone = Math.Clamp(Read("tone", 0), 0, 3);
    readonly string[] tones = { "#202329", "#1B2531", "#26212E", "#171819" };
    string wallPath => Path.Combine(Home, "background.png");
    readonly TextBlock imageProblem = T("", 13, "#FFAF91");
    void LoadPicture(string path, bool keep)
    {
        try
        {
            using var input = File.OpenRead(path);
            if (input.Length > 60 * 1024 * 1024) throw new IOException("Choose an image under 60 MB");
            var bitmap = new BitmapImage();
            bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = input;
            var source = BitmapFrame.Create(input, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (source.PixelHeight < 1 || source.PixelWidth < 1 || source.PixelHeight > 32000 || source.PixelWidth > 32000) throw new IOException("Image dimensions are too large");
            if (source.PixelWidth > source.PixelHeight && source.PixelWidth > 2560) bitmap.DecodePixelWidth = 2560;
            else if (source.PixelHeight > 2560) bitmap.DecodePixelHeight = 2560;
            input.Position = 0;
            bitmap.EndInit(); bitmap.Freeze();
            if (keep)
            {
                var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using (var output = File.Create(wallPath + ".tmp")) encoder.Save(output);
                File.Move(wallPath + ".tmp", wallPath, true);
            }
            if (keep) Put("backgroundMode", "custom"); wallpaper.Source = bitmap; imageProblem.Text = ""; Shade();
        }
        catch (Exception e) { imageProblem.Text = Error(e); }
    }
    void UpdateHeadline()
    {
        string Format(int i)
        {
            var text = headline[i].Text;
            if (place == 0) text = text.Replace("{game}", target != 0 ? "Roblox" : "ConBlox");
            if (pid == 0) text = text.Replace("{time}", "");
            return Expand(text);
        }
        titleText.Text = Format(0); timeText.Text = Format(1); clock.Text = Format(2);
        foreach (var label in new[] { clock, titleText, timeText })
        {
            label.HorizontalAlignment = HorizontalAlignment.Left;
            label.Visibility = label.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            label.TextWrapping = TextWrapping.NoWrap; label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.MaxWidth = Math.Max(88, ActualWidth * .44);
        }
    }
    FrameworkElement SliderRow(string label, double initial, double min, double max, Action<double> change)
    {
        var field = T(initial.ToString("P0"), 14, Ink, true); field.TextAlignment = TextAlignment.Right;
        var s = new Slider { Minimum = min, Maximum = max, Value = initial, VerticalAlignment = VerticalAlignment.Center, Margin = new(12, 6, 12, 6) };
        System.Windows.Automation.AutomationProperties.SetName(s, label);
        s.ValueChanged += (_, _) => { field.Text = s.Value.ToString("P0"); change(s.Value); };
        var row = Lanes((T(label), 144), (s, 0), (field, 68)); row.MinHeight = 42; return row;
    }
    FrameworkElement Settings()
    {
        void WindowsWallpaper()
        {
            var path = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", "") as string;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                imageProblem.Text = "Windows wallpaper unavailable"; return;
            }
            LoadPicture(path, false);
            if (imageProblem.Text == "") Put("backgroundMode", "windows");
        }
        if (Get("backgroundMode") == "windows") WindowsWallpaper();
        else if (File.Exists(wallPath)) LoadPicture(wallPath, false);
        var sample = new Image { Stretch = Stretch.UniformToFill };
        sample.SetBinding(Image.SourceProperty, new System.Windows.Data.Binding("Source") { Source = wallpaper });
        var tile = new Grid { Width = 112, Height = 68, ClipToBounds = true, Background = B("#13171E") };
        tile.Children.Add(Glyph("\uEB9F", 24)); tile.Children.Add(sample);
        var choose = Btn("Choose image", () =>
        {
            var d = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp", Title = "Overlay background" };
            if (d.ShowDialog(this) == true) LoadPicture(d.FileName, true);
        }, true);
        var remove = Btn("Remove", () =>
        {
            try { if (File.Exists(wallPath)) File.Delete(wallPath); Put("backgroundMode", "none"); wallpaper.Source = null; imageProblem.Text = ""; Shade(); }
            catch (Exception e) { imageProblem.Text = Error(e); }
        });
        var picker = Col(T("Overlay background", 16, Ink, true), Row(choose, Btn("Desktop", WindowsWallpaper), remove)); picker.Margin = new(18, 0, 0, 0);
        var appearance = Col(Top(tile, picker, Dock.Left), imageProblem,
            SliderRow("Dimming", darkness, .05, .95, v => { darkness = v; Save("shade", v); Shade(); }),
            SliderRow("Wallpaper opacity", imageOpacity, 0, 1, v => { imageOpacity = v; Save("wallOpacity", v); Shade(); }),
            Rule(), T("Panel color", 15, Ink, true));
        var samples = Row(); var tints = new List<Button>();
        void Repaint()
        {
            for (int j = 0; j < tints.Count; j++) tints[j].BorderBrush = B(j == panelTone ? Mint : Line);
            foreach (var p in pages) p.Frame.Background = B(tones[panelTone]); strip.Background = B(tones[panelTone]);
        }
        foreach (string label in new[] { "Windows", "Navy", "Plum", "Charcoal" })
        {
            int n = tints.Count; var b = Btn(label, () => { panelTone = n; Save("tone", n); Repaint(); });
            b.Background = B(tones[n]); b.BorderThickness = new(1); b.Margin = new(0, 10, 8, 6);
            tints.Add(b); samples.Children.Add(b);
        }
        appearance.Children.Add(samples); Repaint();
        var header = Col(); int fieldIndex = 0;
        var labels = new[] { "Top left", "Subtitle", "Top right" };
        for (int i = 0; i < 3; i++)
        {
            int index = i; var box = headline[i]; box.MaxLength = 160;
            box.GotKeyboardFocus += (_, _) => fieldIndex = index;
            box.TextChanged += (_, _) => { Put("headline" + index, box.Text); UpdateHeadline(); };
            header.Children.Add(Lanes((T(labels[i], 14, Dim), 140), (box, 0), (IconButton("\uE894", "Clear", () => { box.Clear(); box.Focus(); }), 36)));
        }
        var tags = Row();
        foreach (var (key, label) in new[] { ("game", "Game"), ("name", "Username"), ("time", "Session"), ("clock", "Clock"), ("fps", "FPS"), ("online", "Online"), ("friends", "Friends"), ("badges", "Badges"), ("cpu", "CPU"), ("ram", "RAM") })
        {
            tags.Children.Add(Btn(label, () =>
            {
                var box = headline[fieldIndex]; int at = box.SelectionStart;
                var val = (at > 0 && box.Text[at - 1] != ' ' ? " " : "") + "{" + key + "}";
                box.SelectedText = val; box.CaretIndex = Math.Min(box.Text.Length, at + val.Length); box.Focus();
            }));
        }
        header.Children.Add(Caption("Insert into selected line")); header.Children.Add(tags);
        header.Children.Add(Rule());
        header.Children.Add(Row(Btn("Reset", () => { headline[0].Text = "{game}"; headline[1].Text = "{time}"; headline[2].Text = "{clock}"; }), Btn("Hide all", () => { foreach (var b in headline) b.Clear(); })));
        var gameChoices = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        foreach (var label in GameLabels)
        {
            gameChoices.Children.Add(Check(label, Read("field:" + label, true), show =>
            {
                Save("field:" + label, show);
                if (gameFields.TryGetValue(label, out var item)) item.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            }));
        }
        var gamePage = Col(T("Game details", 16, Ink, true), gameChoices, Rule(), T("Toolbar", 16, Ink, true));
        var visibleIcons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
        for (int i = 0; i < pages.Count; i++)
        {
            var p = pages[i]; int index = Slot(p);
            p.Nav.Visibility = Read("dock:" + index, true) ? Visibility.Visible : Visibility.Collapsed;
            visibleIcons.Children.Add(Check(p.Name, p.Nav.Visibility == Visibility.Visible, show =>
            {
                Save("dock:" + index, show); p.Nav.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (!show) { p.Open = false; p.Pinned = false; SaveState(p); SyncPins(); }
            }));
        }
        gamePage.Children.Add(visibleIcons); gamePage.Children.Add(ToolbarOptions());
        var detect = Check("Detect the current game from the Roblox log", logs, SetDetection);
        detect.SetBinding(CheckBox.IsCheckedProperty, new System.Windows.Data.Binding("IsChecked") { Source = detection, Mode = System.Windows.Data.BindingMode.OneWay });
        gamePage.Children.Insert(0, detect);
        var controls = Col(
            KeySettings(), Rule(),
            Row(Btn("Data folder", () => Process.Start(new ProcessStartInfo(Home) { UseShellExecute = true })), Btn("Quit", ExitApp)));
        return Sections([("Appearance", Scroll(appearance)), ("Header", Scroll(header)), ("Widgets", Scroll(gamePage)), ("Keybinds", Scroll(controls)), ("Themes", Scroll(Themes())), ("Updates", Scroll(UpdatesView()))]);
    }
}
