partial class Shell
{
    readonly RichTextBox note = new() { Background = B(Card), Foreground = B(Ink), CaretBrush = B(Mint), BorderThickness = new(0), Padding = new(14), FontSize = 16, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, AllowDrop = false };
    readonly Button noteTabs = Btn("", () => { });
    readonly TextBox noteSearch = Box("", 145, "Find in note");
    readonly TextBox noteName = Box("", 200);
    bool shared = true, loadingNotes;
    int slot;
    DispatcherTimer? saveTimer;
    string NoteKey => "notes:" + (shared ? 0 : universe);
    List<string> titles = new();
    void SaveNotes()
    {
        saveTimer?.Stop(); if (loadingNotes || titles.Count == 0) return;
        var range = new TextRange(note.Document.ContentStart, note.Document.ContentEnd);
        using var ms = new MemoryStream(); range.Save(ms, DataFormats.Rtf);
        Put(NoteKey + ":" + slot, Convert.ToBase64String(ms.ToArray())); titles[slot] = noteName.Text; Save(NoteKey, titles);
    }
    void LoadNotes(int index = 0)
    {
        loadingNotes = true; slot = index;
        titles = Read(NoteKey, new List<string> { "Note 1" });
        if (slot >= titles.Count) titles.Add("Note " + (slot + 1)); noteName.Text = titles[slot]; note.Document.Blocks.Clear();
        var text = Get(NoteKey + ":" + slot); if (text != "")
        {
            try { using var ms = new MemoryStream(Convert.FromBase64String(text)); new TextRange(note.Document.ContentStart, note.Document.ContentEnd).Load(ms, DataFormats.Rtf); } catch { note.AppendText("Unable to load note."); }
        }
        loadingNotes = false; DrawNoteTabs();
    }
    void DrawNoteTabs()
    {
        noteTabs.Content = (shared ? "Global" : "Game") + "  ⌄";
        noteTabs.ToolTip = "Choose note";
    }
    FrameworkElement Notes()
    {
        saveTimer = Timer(600, () => { SaveNotes(); DrawNoteTabs(); }); saveTimer.Stop();
        void Dirty() { if (!loadingNotes) { saveTimer.Stop(); saveTimer.Start(); } }
        note.TextChanged += (_, _) => Dirty(); noteName.TextChanged += (_, _) => Dirty(); LoadNotes();
        var search = noteSearch;
        void Find()
        {
            if (search.Text.Length == 0) return; var pos = note.Document.ContentStart;
            while (pos != null)
            {
                var s = pos.GetTextInRun(LogicalDirection.Forward); int i = s.IndexOf(search.Text, StringComparison.CurrentCultureIgnoreCase);
                if (i >= 0) { note.Selection.Select(pos.GetPositionAtOffset(i), pos.GetPositionAtOffset(i + search.Text.Length)); note.Focus(); return; }
                pos = pos.GetNextContextPosition(LogicalDirection.Forward);
            }
        }
        Enter(search, Find);
        void Export()
        {
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "Rich Text|*.rtf|Text|*.txt", FileName = "ConBlox" };
            if (d.ShowDialog() == true) { using var stream = d.OpenFile(); new TextRange(note.Document.ContentStart, note.Document.ContentEnd).Save(stream, d.FilterIndex == 1 ? DataFormats.Rtf : DataFormats.Text); }
        }
        void Import()
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Text|*.txt;*.md" };
            if (d.ShowDialog() == true) { SaveNotes(); LoadNotes(titles.Count); note.AppendText(File.ReadAllText(d.FileName)); }
        }
        var menu = new ContextMenu();
        void Item(ContextMenu m, string text, Action action) { var i = new MenuItem { Header = text }; i.Click += (_, _) => action(); m.Items.Add(i); }
        noteTabs.Click += (_, _) =>
        {
            SaveNotes(); menu.Items.Clear();
            Item(menu, "Global", () => { SaveNotes(); shared = true; LoadNotes(); });
            Item(menu, "Game", () => { if (universe == 0) { Select(pages[0]); return; } SaveNotes(); shared = false; LoadNotes(); });
            menu.Items.Add(new Separator());
            for (int i = 0; i < titles.Count; i++) { int j = i; Item(menu, titles[i], () => { SaveNotes(); LoadNotes(j); }); }
            menu.PlacementTarget = noteTabs; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom; menu.IsOpen = true;
        };
        noteName.Width = double.NaN; noteName.ToolTip = "Note title"; noteName.Background = Brushes.Transparent; noteName.BorderThickness = new(0); noteName.FontWeight = FontWeights.SemiBold;
        var create = IconButton("\uE710", "New note", () => { SaveNotes(); LoadNotes(titles.Count); SaveNotes(); noteName.SelectAll(); noteName.Focus(); });
        search.Visibility = Visibility.Collapsed;
        var extra = new ContextMenu();
        Item(extra, "Import", Import); Item(extra, "Export", Export);
        var more = IconButton("\uE712", "File", () => extra.IsOpen = true);
        extra.PlacementTarget = more; extra.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        var format = Row(IconButton("\uE8DD", "Bold", () => { EditingCommands.ToggleBold.Execute(null, note); note.Focus(); }),
            IconButton("\uE8DB", "Italic", () => { EditingCommands.ToggleItalic.Execute(null, note); note.Focus(); }),
            IconButton("\uE739", "Checklist", () => { note.Selection.Text = "☐ "; note.Focus(); }),
            IconButton("\uE73A", "Check", () => { note.Selection.Text = "☑ "; note.Focus(); }),
            IconButton("\uE721", "Search", () => { search.Visibility = search.IsVisible ? Visibility.Collapsed : Visibility.Visible; if (search.IsVisible) search.Focus(); }), more, search);
        note.Padding = new(4); note.Background = Brushes.Transparent;
        return Top(EditOnly(Col(Top(noteTabs, Top(create, noteName, Dock.Right), Dock.Left), format)), note);
    }
    readonly Stopwatch race = new();
    readonly TextBlock elapsed = T("00:00:00.000", 34, Mint, true), best = T("", 14, Violet);
    readonly TextBox route = Box("Checkpoint 1, Checkpoint 2, Finish");
    readonly StackPanel splitList = Col();
    readonly List<long> splits = new();
    string[] stages = Array.Empty<string>();
    long[] record = Array.Empty<long>();
    string runKey = "";
    static string Time(long ms) => TimeSpan.FromMilliseconds(ms).ToString(@"hh\:mm\:ss\.fff");
    Button splitAction = null!, pauseAction = null!;
    void UpdateRunButtons()
    {
        bool idle = stages.Length == 0, finished = !idle && splits.Count == stages.Length;
        splitAction.Content = idle ? "Start" : finished ? "New run" : splits.Count == stages.Length - 1 ? "Finish" : "Split";
        splitAction.IsEnabled = idle || finished || race.IsRunning;
        pauseAction.Content = !idle && !race.IsRunning && !finished ? "Resume" : "Pause";
        pauseAction.IsEnabled = !idle && !finished;
        route.Visibility = idle ? Visibility.Visible : Visibility.Collapsed;
    }
    void Split()
    {
        if (stages.Length > 0 && splits.Count == stages.Length) ResetRun();
        if (stages.Length == 0)
        {
            stages = route.Text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries); if (stages.Length == 0) { best.Text = "Enter at least one checkpoint"; return; }
            runKey = $"run:{universe}:{route.Text}"; record = Read(runKey, Array.Empty<long>()); route.IsEnabled = false; race.Restart(); DrawSplits(); return;
        }
        if (!race.IsRunning) return;
        splits.Add(race.ElapsedMilliseconds);
        if (splits.Count == stages.Length)
        {
            race.Stop(); var history = Read("history:" + runKey, new List<long>()); history.Insert(0, splits[^1]); Save("history:" + runKey, history.Take(30).ToArray());
            bool pb = record.Length == 0 || splits[^1] < record[^1]; if (pb) Save(runKey, splits.ToArray());
            Notify("Speedrun", (pb ? "Personal best   " : "Finished   ") + Time(splits[^1]));
        }
        DrawSplits();
    }
    void DrawSplits()
    {
        UpdateRunButtons(); splitList.Children.Clear(); var pb = Read(runKey, Array.Empty<long>()); best.Text = pb.Length == 0 ? "First run" : "Best  " + Time(pb[^1]);
        for (int i = 0; i < stages.Length; i++)
        {
            var value = i < splits.Count ? Time(splits[i]) : "—"; long delta = i < record.Length && i < splits.Count ? splits[i] - record[i] : 0;
            var diff = T(i < record.Length && i < splits.Count ? $"{delta / 1000d:+0.000;-0.000;0} s" : "", 12, delta > 0 ? "#FF987E" : Mint);
            var stageName = T(stages[i], 14, i == splits.Count ? Mint : Ink, i == splits.Count);
            var timing = T(value, 14); timing.FontFamily = new("Consolas"); timing.TextAlignment = TextAlignment.Right;
            var line = Lanes((T($"{i + 1:D2}", 12, Dim), 30), (stageName, 0), (diff, -1), (timing, -1)); line.MinHeight = 36;
            splitList.Children.Add(line);
        }
        if (splits.Count == stages.Length) splitList.Children.Add(T("Recent runs   " + string.Join("    ", Read("history:" + runKey, Array.Empty<long>()).Take(5).Select(Time))));
    }
    void PauseRun() { if (stages.Length == 0 || splits.Count == stages.Length) return; if (race.IsRunning) race.Stop(); else race.Start(); best.Text = race.IsRunning ? "Running" : "Paused"; UpdateRunButtons(); }
    void ResetRun()
    {
        if (stages.Length > splits.Count && MessageBox.Show("Reset this run?", "ConBlox", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        race.Reset(); splits.Clear(); stages = []; splitList.Children.Clear(); route.IsEnabled = true; best.Text = ""; UpdateRunButtons();
    }
    FrameworkElement RunPage()
    {
        elapsed.FontFamily = new("Consolas"); Timer(40, () => { if (elapsed.IsVisible) elapsed.Text = Time(race.ElapsedMilliseconds); if (tiles.Count > 8 && tiles[8].Host.IsVisible) tiles[8].Label.Text = TileText(tiles[8].Spec.Text); });
        route.Text = Get("route", route.Text); route.TextChanged += (_, _) => Put("route", route.Text);
        splitAction = Btn("Start", Split, true); pauseAction = Btn("Pause", PauseRun); UpdateRunButtons();
        var checkpointTitle = T("Checkpoints separated by commas", 13, Dim);
        checkpointTitle.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Visibility") { Source = route });
        var contents = Col(elapsed, best, Row(splitAction, pauseAction, Btn("Reset", ResetRun)), runKeys, Rule(), checkpointTitle, route, splitList);
        contents.Margin = new(0, 0, 9, 0);
        return new ScrollViewer { Content = contents, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }
    FrameworkElement TimersPage()
    {
        var list = Col(); var countdowns = new Dictionary<TextBlock, string>();
        var input = Box("", double.NaN, "Timer name"); input.MaxLength = 50; input.Margin = new(0, 0, 0, 8);
        var placeholder = T("Timer name", 14, Dim); placeholder.IsHitTestVisible = false; placeholder.Margin = new(12, 0, 0, 8);
        input.TextChanged += (_, _) => placeholder.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var name = new Grid(); name.Children.Add(input); name.Children.Add(placeholder);
        TextBox hours = Box("00"), minutes = Box("05"), seconds = Box("00");
        var error = T("", 13, "#FFAF91");
        FrameworkElement Dial(TextBox box, int limit, string title)
        {
            box.MaxLength = 2; box.TextAlignment = TextAlignment.Center; box.Margin = new(3, 0, 3, 0); box.Padding = new(0, 2, 0, 2);
            box.FontFamily = new("Segoe UI Variable Display, Segoe UI"); box.FontSize = 36; box.FontWeight = FontWeights.SemiBold;
            box.Background = Brushes.Transparent; box.BorderThickness = new(0); box.ToolTip = title;
            System.Windows.Automation.AutomationProperties.SetName(box, title);
            box.GotKeyboardFocus += (_, _) => Dispatcher.InvokeAsync(box.SelectAll);
            box.PreviewTextInput += (_, e) => e.Handled = !e.Text.All(char.IsAsciiDigit);
            box.LostFocus += (_, _) => { if (int.TryParse(box.Text, out var n)) box.Text = n.ToString("D2"); };
            void Step(int delta) { int.TryParse(box.Text, out int n); box.Text = ((n + limit + delta) % limit).ToString("D2"); }
            var up = IconButton("\uE70E", "Increase", () => Step(1), 13);
            var down = IconButton("\uE70D", "Decrease", () => Step(-1), 13);
            up.HorizontalAlignment = down.HorizontalAlignment = HorizontalAlignment.Center; up.Width = down.Width = 54; up.Height = down.Height = 26;
            var caption = T(title, 13, Dim); caption.HorizontalAlignment = HorizontalAlignment.Center; caption.Margin = new(0, 0, 0, 4);
            var panel = Col(up, box, caption, down); panel.Margin = new(4, 4, 4, 4); return panel;
        }
        var values = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        values.Children.Add(Dial(hours, 24, "Hours")); values.Children.Add(Dial(minutes, 60, "Minutes")); values.Children.Add(Dial(seconds, 60, "Seconds"));
        void Add()
        {
            if (!int.TryParse(hours.Text, out int h) || !int.TryParse(minutes.Text, out int m) || !int.TryParse(seconds.Text, out int s) || h is < 0 or > 23 || m is < 0 or > 59 || s is < 0 or > 59 || m + s + h == 0) { error.Text = "Enter a duration between 1 second and 23:59:59"; return; }
            error.Text = "";
            var title = string.IsNullOrWhiteSpace(input.Text) ? "Timer" : input.Text.Trim();
            var span = new TimeSpan(h, m, s); var label = T(span.ToString(), 22, Ink, true); var watch = Stopwatch.StartNew();
            var bar = new ProgressBar { Minimum = 0, Maximum = 1, Value = 1, Height = 4, Foreground = B(Mint), Margin = new(0, 10, 0, 0) };
            Button pause = null!; Border row = null!;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += (_, _) =>
            {
                var left = span - watch.Elapsed; bar.Value = Math.Clamp(left.TotalSeconds / span.TotalSeconds, 0, 1);
                if (left <= TimeSpan.Zero)
                {
                    timer.Stop(); watch.Stop(); label.Text = "Done"; pause.IsEnabled = false;
                    Notify("Timer", title + " finished"); if (Read("notify:Timer", true)) System.Media.SystemSounds.Asterisk.Play();
                }
                else label.Text = TimeSpan.FromSeconds(Math.Ceiling(left.TotalSeconds)).ToString(@"hh\:mm\:ss");
            };
            pause = IconButton("\uE769", "Pause", () =>
            {
                if (watch.IsRunning) { watch.Stop(); pause.Content = Glyph("\uE768"); pause.ToolTip = "Resume"; }
                else { watch.Start(); pause.Content = Glyph("\uE769"); pause.ToolTip = "Pause"; }
            });
            var buttons = Row(pause, IconButton("\uE72C", "Restart", () => { watch.Restart(); pause.IsEnabled = true; pause.ToolTip = "Pause"; pause.Content = Glyph("\uE769"); timer.Start(); }),
                IconButton("\uE74D", "Delete", () => { timer.Stop(); countdowns.Remove(label); list.Children.Remove(row); editingOnly.Remove(pause.Parent as FrameworkElement ?? pause); }));
            row = Pad(Col(Top(EditOnly(buttons), Col(T(title, 13, Dim), label), Dock.Right), bar), 14);
            countdowns[label] = title; list.Children.Insert(0, row); timer.Start(); input.Clear();
        }
        foreach (var box in new[] { input, hours, minutes, seconds }) Enter(box, Add);
        var shortcuts = Row();
        foreach (var n in new[] { 1, 5, 15, 30 }) shortcuts.Children.Add(Btn(n + " min", () => { hours.Text = seconds.Text = "00"; minutes.Text = n.ToString("D2"); error.Text = ""; }));
        var start = Btn("Start", Add, true); start.Margin = new(0, 4, 0, 4); start.MinWidth = 106;
        var commands = new DockPanel(); commands.Children.Add(start); DockPanel.SetDock(start, Dock.Right); commands.Children.Add(shortcuts);
        var timerForm = Col(name, Pad(values, 4, "#15191F"), commands, error);
        timerForm.SizeChanged += (_, _) => DockPanel.SetDock(start, timerForm.ActualWidth < 422 ? Dock.Bottom : Dock.Right);
        var timerContent = Col(list, EditOnly(timerForm)); timerContent.Margin = new(0, 0, 14, 0);
        var countdown = Scroll(timerContent);
        error.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Text.Length") { Source = error, Converter = new NonEmpty() });
        var now = T("00:00:00.000", 42, Ink, true); var local = T("", 44, Ink, true); var date = T("", 16, Dim);
        foreach (var t in new[] { now, local, date }) { t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new(0, 12, 0, 8); Typography.SetNumeralAlignment(t, FontNumeralAlignment.Tabular); }
        var sw = new Stopwatch();
        int timerMode = Read("timerPage", 0);
        timerSummary = () => timerMode switch { 1 => Time(sw.ElapsedMilliseconds), 2 => DateTime.Now.ToString("HH:mm:ss"), _ => countdowns.Count == 0 ? "No active timers" : string.Join("\n", countdowns.Reverse().Select(x => x.Value + "   " + x.Key.Text)) }; Button run = null!;
        run = Btn("Start", () => { if (sw.IsRunning) { sw.Stop(); run.Content = "Resume"; } else { sw.Start(); run.Content = "Pause"; } }, true);
        var actions = Row(run, Btn("Reset", () => { sw.Reset(); run.Content = "Start"; })); actions.HorizontalAlignment = HorizontalAlignment.Center;
        Timer(40, () => { if (now.IsVisible) now.Text = Time(sw.ElapsedMilliseconds); });
        Timer(500, () => { if (local.IsVisible) { local.Text = DateTime.Now.ToString("HH:mm:ss"); date.Text = DateTime.Now.ToString("dddd, d MMMM"); } });
        var tabs = Sections([("Timer", countdown), ("Stopwatch", Col(now, EditOnly(actions))), ("Clock", Col(local, date))], Read("timerPage", 0), i => { timerMode = i; Save("timerPage", i); });
        EditOnly(((DockPanel)tabs).Children[0] as FrameworkElement ?? tabs);
        return tabs;
    }
}
