using Microsoft.Win32;

partial class Shell
{
    sealed record GuideEntry(string Id, string Title, long PlaceId);
    static readonly GuideEntry beeGuide = new("bss", "Bee Swarm Simulator", 1537690962);
    const string guideFilter = "ConBlox guide|*.conblox.json;*.json";
    readonly List<GuideEntry> guides = Read("guide:index", new List<GuideEntry>());
    readonly Border guideHost = new();
    readonly TextBlock guideMessage = T("", 13, "#FFAF91");
    readonly ComboBox guideList = new() { Margin = new(0, 3, 8, 3), HorizontalContentAlignment = HorizontalAlignment.Stretch };
    readonly ScrollViewer guideScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly StackPanel guideTools = Col();
    FrameworkElement guideReader = null!;
    GuideEntry? selectedGuide;
    GuideFile? activeGuide;
    HashSet<int> guideChecks = new();
    int focusedTip = -1;
    string guideTip = "Create a guide for this game.";
    (long place, long root)? guideContext;
    bool choosingGuide, manualGuide;

    FrameworkElement GuidesPage()
    {
        guideMessage.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Text.Length") { Source = guideMessage, Converter = new NonEmpty() });
        System.Windows.Automation.AutomationProperties.SetName(guideList, "Game guide");
        guideList.SelectionChanged += (_, _) =>
        {
            if (choosingGuide || guideList.SelectedItem is not ComboBoxItem { Tag: GuideEntry entry }) return;
            ChooseGuide(entry, true);
        };
        var import = Btn("Import", ImportGuide); import.Margin = new(0, 4, 0, 4);
        var bar = Lanes((guideList, 0), (Btn("+ New", () => EditGuide(null, null), true), -1), (import, -1));
        guideReader = Top(Col(bar, guideTools), guideScroll);
        guideHost.Child = guideReader;
        MatchGuide();
        return Top(guideMessage, guideHost, Dock.Bottom);
    }

    bool Matches(GuideEntry entry) => entry.PlaceId > 0 && (entry.PlaceId == place || entry.PlaceId == root);

    void MatchGuide()
    {
        if (guideContext == (place, root)) return;
        bool keep = manualGuide && guideContext?.place == place;
        guideContext = (place, root);
        var all = guides.Append(beeGuide).ToArray();
        var match = all.FirstOrDefault(e => e.PlaceId == place && place > 0)
            ?? all.FirstOrDefault(Matches) ?? guides.FirstOrDefault(e => e.PlaceId == 0)
            ?? (place == 0 ? all[0] : null);
        var preferred = Get("guide:chosen:" + place);
        var saved = all.FirstOrDefault(e => e.Id == preferred && (place == 0 || Matches(e) || e.PlaceId == 0));
        ChooseGuide(keep ? selectedGuide : saved ?? match, keep);
    }

    void ChooseGuide(GuideEntry? entry, bool manual)
    {
        manualGuide = manual;
        if (guideHost.Child == guideReader) guideMessage.Text = "";
        choosingGuide = true;
        try
        {
            guideList.Items.Clear();
            if (entry == null)
                guideList.Items.Add(new ComboBoxItem { Content = "Choose a guide…", IsEnabled = false });
            foreach (var item in guides.Append(beeGuide).OrderByDescending(Matches).ThenBy(e => e.PlaceId != 0))
            {
                string tag = item == beeGuide ? "BSS sample" : item.PlaceId == 0 ? "All games" : Matches(item) ? "This game" : "Place " + item.PlaceId;
                var text = T(item.Title + "   ·   " + tag);
                text.TextWrapping = TextWrapping.NoWrap; text.TextTrimming = TextTrimming.CharacterEllipsis;
                var choice = new ComboBoxItem { Tag = item, Content = text, ToolTip = text.Text };
                guideList.Items.Add(choice);
                if (item == entry) guideList.SelectedItem = choice;
            }
            if (entry == null) guideList.SelectedIndex = 0;
            selectedGuide = entry;
            activeGuide = null;
            guideChecks = new();
            focusedTip = -1;
            if (entry != null)
            {
                activeGuide = entry == beeGuide ? GuideFile.Example() : GuideFile.Parse(Get("guide:file:" + entry.Id));
                guideChecks = Read("guide:checks:" + entry.Id, new HashSet<int>());
                focusedTip = Read("guide:tip:" + entry.Id, -1);
                if (focusedTip < 0 || focusedTip >= activeGuide.Blocks.Count || activeGuide.Blocks[focusedTip].Kind != "tip") focusedTip = -1;
                if (manual && (place == 0 || Matches(entry) || entry.PlaceId == 0)) Put("guide:chosen:" + place, entry.Id);
            }
        }
        catch (Exception ex) { guideMessage.Text = Error(ex); }
        finally { choosingGuide = false; }
        DrawGuide();
    }

    void DrawGuide()
    {
        guideTools.Children.Clear(); guideScroll.ScrollToHome();
        if (activeGuide == null || selectedGuide == null)
        {
            guideTip = "Create a guide for this game.";
            guideScroll.Content = Pad(Col(T("No guide for this place", 18, Ink, true),
                T("Create a page with tips, tasks and images or explore the built-in example.", 14, Dim),
                Row(Btn("New guide", () => EditGuide(null, null), true), Btn("View BSS sample", () => ChooseGuide(beeGuide, true)))));
            if (selectedGuide != null) guideTools.Children.Add(Btn("Remove unreadable guide", DeleteGuide));
            return;
        }
        var page = activeGuide;
        var edit = Btn(selectedGuide == beeGuide ? "Customize" : "Edit", () => EditGuide(page, selectedGuide == beeGuide ? null : selectedGuide));
        var actions = Row(edit, Btn("Export", ExportGuide));
        if (selectedGuide != beeGuide)
        {
            actions.Children.Add(IconButton("\uE8C8", "Duplicate guide", () => EditGuide(page with { Title = page.Title[..Math.Min(page.Title.Length, 73)] + " (copy)" }, null)));
            actions.Children.Add(IconButton("\uE74D", "Delete guide", DeleteGuide));
        }
        var scope = T(page.PlaceId == 0 ? "All games" : (Matches(selectedGuide) ? "This game  ·  " : "") + "Place " + page.PlaceId, 12, Dim);
        guideTools.Children.Add(Lanes((scope, 0), (actions, -1)));
        guideScroll.Content = GuideContent(page, true);
    }

    FrameworkElement GuideContent(GuideFile page, bool interactive)
    {
        var body = Col(); body.Margin = new(0, 2, 8, 4);
        var tasks = new Dictionary<int, CheckBox>();
        var tips = new Dictionary<int, Button>();
        var count = T("", 13, Mint, true);
        var progress = new ProgressBar { Height = 4, VerticalAlignment = VerticalAlignment.Center, Margin = new(10, 0, 8, 0), Foreground = B(Mint) };
        void Update()
        {
            int done = tasks.Values.Count(c => c.IsChecked == true);
            progress.Value = tasks.Count == 0 ? 0 : 100d * done / tasks.Count;
            count.Text = $"{done} / {tasks.Count}";
            if (!interactive) return;
            foreach (var (index, pin) in tips)
            {
                bool chosen = focusedTip == index;
                pin.Background = B(chosen ? Raised : "Transparent");
                pin.Content = Glyph(chosen ? "\uE77A" : "\uE718", 15, chosen ? Mint : Ink);
                pin.ToolTip = chosen ? "Resume automatic HUD tips" : "Show this tip in the HUD";
                System.Windows.Automation.AutomationProperties.SetName(pin, (string)pin.ToolTip);
            }
            if (focusedTip >= 0) { guideTip = page.Blocks[focusedTip].Text; return; }
            var next = tasks.FirstOrDefault(x => x.Value.IsChecked != true);
            guideTip = next.Value != null ? $"[{done}/{tasks.Count}] " + page.Blocks[next.Key].Text :
                (tasks.Count == 0 ? "" : "All tasks complete. ") + (page.Blocks.FirstOrDefault(b => b.Kind == "tip")?.Text
                ?? (tasks.Count == 0 ? page.Blocks.FirstOrDefault(b => b.Text.Length > 0)?.Text : "") ?? "");
        }
        void Mark()
        {
            if (!interactive || selectedGuide == null) return;
            guideChecks = tasks.Where(kv => kv.Value.IsChecked == true).Select(kv => kv.Key).ToHashSet();
            Save("guide:checks:" + selectedGuide.Id, guideChecks); Update();
        }
        if (page.Blocks.Any(b => b.Kind == "task"))
        {
            var reset = IconButton("\uE72C", "Reset checklist", () => { foreach (var box in tasks.Values) box.IsChecked = false; Mark(); });
            reset.IsEnabled = interactive;
            var title = T(page.Title, 19, Ink, true);
            body.Children.Add(Lanes((title, 0), (count, -1), (progress, 84), (reset, -1)));
        }
        else body.Children.Add(T(page.Title, 19, Ink, true));
        for (int i = 0; i < page.Blocks.Count; i++)
        {
            var block = page.Blocks[i];
            switch (block.Kind)
            {
                case "heading":
                    var heading = T(block.Text, 16, Ink, true); heading.Margin = new(0, 8, 0, 3);
                    body.Children.Add(heading);
                    break;
                case "tip":
                    var icon = Glyph("\uEA80", 18, Mint); icon.Margin = new(0, 0, 12, 0);
                    int index = i;
                    var pin = IconButton("\uE718", "Show this tip in the HUD", () =>
                    {
                        if (!interactive || selectedGuide == null) return;
                        focusedTip = focusedTip == index ? -1 : index;
                        Save("guide:tip:" + selectedGuide.Id, focusedTip);
                        Update();
                    });
                    if (interactive) tips.Add(i, pin); else pin.Visibility = Visibility.Collapsed;
                    body.Children.Add(Pad(Lanes((icon, -1), (T(block.Text), 0), (pin, -1)), 10, Selected));
                    break;
                case "task":
                    var c = Check("", interactive && guideChecks.Contains(i), _ => Mark());
                    c.Content = T(block.Text); c.IsEnabled = interactive; c.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                    System.Windows.Automation.AutomationProperties.SetName(c, block.Text);
                    body.Children.Add(c); tasks.Add(i, c);
                    break;
                case "image":
                    var image = new Image { Source = block.Preview, Stretch = Stretch.Uniform, MaxHeight = 340, Margin = new(0, 6, 0, 4) };
                    System.Windows.Automation.AutomationProperties.SetName(image, block.Text);
                    body.Children.Add(image);
                    if (block.Text.Length != 0) body.Children.Add(T(block.Text, 12, Dim));
                    break;
            }
        }
        Update();
        return body;
    }

    void SaveGuide(GuideFile page, GuideEntry? original)
    {
        string json = page.Encode();
        var entry = new GuideEntry(original?.Id ?? Guid.NewGuid().ToString("N"), page.Title, page.PlaceId);
        var updated = guides.Where(g => g.Id != entry.Id).Prepend(entry).ToList();
        var checks = new HashSet<int>();
        int tip = -1;
        if (original != null)
        {
            var old = GuideFile.Parse(Get("guide:file:" + original.Id));
            var completed = Read("guide:checks:" + original.Id, new HashSet<int>());
            int priorTip = Read("guide:tip:" + original.Id, -1);
            if (priorTip >= 0 && priorTip < old.Blocks.Count)
                tip = page.Blocks.FindIndex(b => b.Kind == "tip" && b.Text == old.Blocks[priorTip].Text);
            var labels = old.Blocks.Where((b, i) => b.Kind == "task" && completed.Contains(i)).Select(b => b.Text).ToList();
            for (int i = 0; i < page.Blocks.Count; i++)
                if (page.Blocks[i].Kind == "task" && labels.Remove(page.Blocks[i].Text)) checks.Add(i);
        }
        WriteBatch(() =>
        {
            Put("guide:file:" + entry.Id, json);
            Save("guide:checks:" + entry.Id, checks);
            Save("guide:tip:" + entry.Id, tip);
            Save("guide:index", updated);
        });
        guides.Clear(); guides.AddRange(updated);
        guideHost.Child = guideReader;
        ChooseGuide(entry, true);
    }

    void DeleteGuide()
    {
        if (selectedGuide is not { } entry || entry == beeGuide) return;
        if (MessageBox.Show(this, $"Delete “{entry.Title}” and its checklist progress?", "ConBlox", MessageBoxButton.YesNo,
            MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        try
        {
            var updated = guides.Where(g => g.Id != entry.Id).ToList();
            WriteBatch(() =>
            {
                Forget("guide:file:" + entry.Id); Forget("guide:checks:" + entry.Id); Forget("guide:tip:" + entry.Id);
                Save("guide:index", updated);
            });
            guides.Remove(entry); guideContext = null; MatchGuide();
        }
        catch (Exception ex) { guideMessage.Text = Error(ex); }
    }

    void ImportGuide()
    {
        var dialog = new OpenFileDialog { Filter = guideFilter, Title = "Import a ConBlox guide" };
        try { if (dialog.ShowDialog(this) == true) EditGuide(GuideFile.Open(dialog.FileName), null); }
        catch (Exception ex) { guideMessage.Text = Error(ex); }
    }

    void ExportGuide()
    {
        if (activeGuide == null) return;
        var dialog = new SaveFileDialog { Filter = "ConBlox guide|*.conblox.json", DefaultExt = ".conblox.json", FileName = "guide.conblox.json" };
        try { if (dialog.ShowDialog(this) == true) { activeGuide.Export(dialog.FileName); guideMessage.Text = ""; } }
        catch (Exception ex) { guideMessage.Text = Error(ex); }
    }
}
