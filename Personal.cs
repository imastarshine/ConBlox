partial class Shell
{
    DateTime? sessionStart;
    record Visit(long Place, string Name, DateTime Start, int Seconds);
    void SaveSession()
    {
        if (sessionStart is not DateTime start) return;
        sessionStart = null;
        if (testing || place == 0) return;
        var list = Read("visits", new List<Visit>()); list.Insert(0, new(place, gameName, start, (int)(DateTime.Now - start).TotalSeconds)); Save("visits", list.Take(400).ToList());
    }
    void Sessions()
    {
        var list = Read("visits", new List<Visit>());
        if (sessionStart is DateTime start) list.Insert(0, new(place, gameName, start, (int)(DateTime.Now - start).TotalSeconds));
        var body = Col();
        foreach (var days in new[] { 1, 7, 30 }) body.Children.Add(T((days == 1 ? "Today" : days + " days") + "    " + TimeSpan.FromSeconds(list.Where(v => v.Start >= DateTime.Today.AddDays(1 - days)).Sum(v => v.Seconds)).ToString(@"d\d\ hh\:mm")));
        body.Children.Add(Rule());
        foreach (var visit in list.Take(60))
        {
            body.Children.Add(Top(Btn("Open", () => { ClosePopup(); Switch(visit.Place, 0); Select(pages[0]); }), Col(T(visit.Name, 14, Ink, true), T($"{visit.Start:g}     {TimeSpan.FromSeconds(visit.Seconds):hh\\:mm\\:ss}", 12, Dim)), Dock.Right));
        }
        ShowPopup("Session history", body, 530);
    }
    FrameworkElement Themes()
    {
        var saved = Read("themes", new Dictionary<string, Dictionary<string, string>>());
        var name = Box("My theme", 158); var message = T("", 13, Dim);
        var boxes = new Dictionary<string, TextBox>(); var body = Col();
        foreach (var (label, key) in new[] { ("Panel", "#202329"), ("Surface", Card), ("Buttons", Raised), ("Text", Ink), ("Secondary text", Dim), ("Accent", Mint), ("Borders", Line), ("Input", "#151820"), ("Accent text", "#0C2420") })
        {
            var box = Box("", 116); boxes[key] = box; var sample = new Border { Width = 28, Height = 24, CornerRadius = new(4), Margin = new(0, 0, 8, 0) };
            box.TextChanged += (_, _) => { sample.Background = Hex(box.Text) ? new SolidColorBrush((Color)ColorConverter.ConvertFromString(box.Text)) : Brushes.Transparent; };
            body.Children.Add(Lanes((T(label), 0), (sample, -1), (box, -1)));
        }
        void Populate(Dictionary<string, string> values)
        {
            foreach (var pair in boxes) pair.Value.Text = values.TryGetValue(pair.Key, out var value) ? value : ((SolidColorBrush)B(pair.Key)).Color.ToString().Remove(1, 2);
        }
        void Apply(Dictionary<string, string> values)
        {
            panelTone = 0; Save("tone", 0); UI.ApplyTheme(values); Populate(values); SyncPins();
        }
        Populate(UI.Theme);
        var menu = new ContextMenu();
        void SaveTheme()
        {
            if (boxes.Values.Any(b => !Hex(b.Text)) || name.Text.Trim() == "") { message.Text = "Use a name and #RRGGBB colors"; return; }
            var theme = boxes.ToDictionary(p => p.Key, p => p.Value.Text); theme[Violet] = theme[Mint]; saved[name.Text.Trim()] = theme; Save("themes", saved); Apply(theme); message.Text = "Saved";
        }
        var actions = Row(name, Btn("Save and apply", SaveTheme, true), Btn("Load", () =>
        {
            menu.Items.Clear(); foreach (var pair in saved) { var item = new MenuItem { Header = pair.Key }; item.Click += (_, _) => { name.Text = pair.Key; Apply(pair.Value); }; menu.Items.Add(item); }
            if (saved.Count > 0) menu.IsOpen = true; else message.Text = "Save your first theme";
        }), Btn("Windows", () => { Apply(new()); message.Text = "Using Windows colors"; }));
        var files = Row(Btn("Export JSON", () =>
        {
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "Theme|*.json", FileName = "ConBlox.json" }; if (d.ShowDialog() != true) return;
            try { File.WriteAllText(d.FileName, JsonSerializer.Serialize(boxes.ToDictionary(k => k.Key, k => k.Value.Text))); } catch (Exception e) { message.Text = Error(e); }
        }), Btn("Import JSON", () =>
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Theme|*.json" }; if (d.ShowDialog() != true) return;
            try
            {
                if (new FileInfo(d.FileName).Length > 32000) throw new Exception(); var v = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(d.FileName))!;
                if (!boxes.Keys.All(k => v.TryGetValue(k, out var val) && Hex(val))) throw new Exception(); Populate(v); name.Text = Path.GetFileNameWithoutExtension(d.FileName); message.Text = "Imported. Save to apply.";
            }
            catch { message.Text = "Invalid theme"; }
        }));
        return Col(actions, message, body, files);
    }
}
