using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Win32;

static class BasicSettings
{
    public static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    public static string FileName => Path.Combine(Local, "Roblox", "GlobalBasicSettings_13.xml");
    public static readonly Dictionary<string, (string label, double min, double max)> Numbers = new()
    {
        ["FramerateCap"] = ("Frame rate limit", 0, 1000),
        ["GraphicsQualityLevel"] = ("Graphics quality", 0, 21),
        ["SavedQualityLevel"] = ("Saved quality", 0, 10),
        ["MouseSensitivity"] = ("Mouse sensitivity", 0, 10),
        ["GamepadCameraSensitivity"] = ("Controller sensitivity", 0, 10),
        ["MasterVolume"] = ("Volume", 0, 1),
        ["PartyVoiceVolume"] = ("Party volume", 0, 1),
        ["VoiceChatVolume"] = ("Voice chat", 0, 1),
        ["HapticStrength"] = ("Vibration", 0, 1),
        ["PreferredTransparency"] = ("Transparency", 0, 1),
        ["UIScaleMultiplierHundredths"] = ("UI scale × 100", 0, 200),
        ["MouseSensitivityFirstPerson.X"] = ("First person  X", 0, 10),
        ["MouseSensitivityFirstPerson.Y"] = ("First person  Y", 0, 10),
        ["MouseSensitivityThirdPerson.X"] = ("Third person  X", 0, 10),
        ["MouseSensitivityThirdPerson.Y"] = ("Third person  Y", 0, 10),
        ["StartScreenSize.X"] = ("Window width", 0, 16384),
        ["StartScreenSize.Y"] = ("Window height", 0, 16384)
    };
    public static readonly Dictionary<string, string> Flags = new()
    {
        ["Fullscreen"] = "Fullscreen",
        ["StartMaximized"] = "Start maximized",
        ["PerformanceStatsVisible"] = "Roblox performance stats",
        ["CameraYInverted"] = "Invert camera Y axis",
        ["ChatVisible"] = "Show chat",
        ["PlayerListVisible"] = "Player list",
        ["PlayerNamesEnabled"] = "Player names",
        ["ReducedMotion"] = "Reduce motion",
        ["ReadAloud"] = "Read aloud",
        ["ChatTranslationEnabled"] = "Chat translation",
        ["VignetteEnabled"] = "Vignette",
        ["VREnabled"] = "VR",
        ["MaxQualityEnabled"] = "Maximum quality"
    };
    public static XDocument Open(string file)
    {
        using var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 8_000_000 });
        var doc = XDocument.Load(reader, LoadOptions.PreserveWhitespace); Fields(doc); return doc;
    }
    public static Dictionary<string, XElement> Fields(XDocument doc)
    {
        var props = doc.Root?.Elements("Item").SingleOrDefault(e => (string?)e.Attribute("class") == "UserGameSettings")?.Element("Properties") ?? throw new InvalidDataException("Missing UserGameSettings");
        var fields = new Dictionary<string, XElement>();
        foreach (var el in props.Elements())
        {
            string key = (string?)el.Attribute("name") ?? "";
            if (el.Name == "Vector2")
            {
                foreach (var child in el.Elements()) if (Numbers.ContainsKey(key + "." + child.Name)) fields.Add(key + "." + child.Name, child);
            }
            else if ((Flags.ContainsKey(key) && el.Name == "bool") || (Numbers.ContainsKey(key) && el.Name.LocalName is "float" or "token" or "int")) fields.Add(key, el);
        }
        return fields;
    }
    public static string Value(string key, string raw, XElement element)
    {
        if (Flags.ContainsKey(key)) return bool.Parse(raw) ? "true" : "false";
        var rule = Numbers[key]; var s = raw.Trim().Replace(',', '.');
        if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || !double.IsFinite(number) || number < rule.min || number > rule.max ||
        (element.Name.LocalName is "int" or "token" && number != Math.Truncate(number))) throw new ArgumentException($"{rule.label}  enter a value from {rule.min} to {rule.max}");
        return number.ToString("R", CultureInfo.InvariantCulture);
    }
    public static string Write(string path, Dictionary<string, string> changes, string? restore = null)
    {
        var doc = Open(restore ?? path); var fields = Fields(doc);
        foreach (var (key, raw) in changes) fields[key].Value = Value(key, raw, fields[key]);
        var backup = path + ".ConBlox." + DateTime.Now.ToString("yyyyMMdd-HHmmss-fffffff") + ".bak"; string tmp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            if (restore == null) doc.Save(tmp, SaveOptions.DisableFormatting); else File.Copy(restore, tmp);
            Open(tmp); File.Replace(tmp, path, backup); return backup;
        }
        finally { if (File.Exists(tmp)) File.Delete(tmp); }
    }
    public static string Handler()
    {
        var cmd = Registry.GetValue(@"HKEY_CLASSES_ROOT\roblox\shell\open\command", "", "") as string ?? "";
        var match = Regex.Match(cmd, @"(?i)^\s*""?([^""]+?\.exe)""?(?:\s|$)");
        return match.Success ? match.Groups[1].Value : "";
    }
    public static string? Launcher()
    {
        string handler = Handler();
        if (IsStrap(handler)) return handler;
        foreach (string s in new[] { "Bloxstrap", "Corestrap" }) { var candidate = Path.Combine(Local, s, s + ".exe"); if (IsStrap(candidate)) return candidate; }
        return null;
    }
    public static bool IsStrap(string path) => File.Exists(path) && Regex.IsMatch(Path.GetFileName(path), @"^(Bloxstrap|Corestrap)\.exe$", RegexOptions.IgnoreCase);
    public static void Start(long place, string? launcher)
    {
        if (launcher != null)
        {
            if (!IsStrap(launcher)) throw new FileNotFoundException("Launcher not found");
            var p = new ProcessStartInfo(launcher) { UseShellExecute = false }; p.ArgumentList.Add("-player");
            if (place > 0) p.ArgumentList.Add("roblox://placeId=" + place); Process.Start(p);
        }
        else if (place > 0) Process.Start(new ProcessStartInfo("roblox://placeId=" + place) { UseShellExecute = true });
        else Process.Start(new ProcessStartInfo("roblox:") { UseShellExecute = true });
    }
}
partial class Shell
{
    bool applying;
    FrameworkElement Editor()
    {
        var fields = Col(); var info = T("", 13, Mint); var detected = BasicSettings.Launcher(); var handler = BasicSettings.Handler();
        var launcher = Get("launcher", detected ?? ""); if (!BasicSettings.IsStrap(launcher)) launcher = "";
        var chosen = T("", 13, Violet); void UpdateLauncher() { chosen.Text = launcher.Length > 0 ? launcher : "Windows default    " + Path.GetFileName(handler); Put("launcher", launcher); }
        chosen.Text = launcher.Length > 0 ? launcher : "Windows default    " + Path.GetFileName(handler);
        var location = BasicSettings.FileName;
        var changes = new Dictionary<string, string>(); var baselines = new Dictionary<string, string>();
        var fieldsMap = new Dictionary<string, XElement>();
        var count = T("No changes", 13, Dim);
        var search = Box("", double.NaN, "Search settings");
        var tabsBar = Row();
        var rows = new List<(string group, string terms, Border row)>();
        var launchPanel = Col();
        var empty = T("No matching settings", 14, Dim);
        var groups = new[] { "Graphics", "Controls", "Audio", "Interface", "Launcher" };
        string group = groups[0];
        var invalid = new HashSet<string>();
        var buttons = new List<Button>();
        var body = Col(fields, launchPanel, empty); body.Margin = new(0, 0, 18, 0); var fieldScroller = Scroll(body);
        string Section(string key) => key switch
        {
            "FramerateCap" or "Fullscreen" or "StartMaximized" or "SavedQualityLevel" or "GraphicsQualityLevel" or "MaxQualityEnabled" or "PerformanceStatsVisible" or "VignetteEnabled" => groups[0],
            "MasterVolume" or "PartyVoiceVolume" or "VoiceChatVolume" or "ReadAloud" => groups[2],
            "CameraYInverted" or "GamepadCameraSensitivity" or "HapticStrength" or "VREnabled" => groups[1],
            _ when key.StartsWith("Mouse") => groups[1],
            _ when key.StartsWith("StartScreen") => groups[0],
            _ => groups[3]
        };
        void Filter()
        {
            string term = search.Text.Trim();
            foreach (var b in buttons) { bool active = term == "" && b.Content.ToString() == group; b.Foreground = B(active ? Mint : Dim); b.Background = B(active ? Selected : "Transparent"); }
            int shown = 0;
            foreach (var item in rows)
            {
                bool show = term.Length > 0 ? item.terms.Contains(term, StringComparison.OrdinalIgnoreCase) : item.group == group;
                item.row.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (show) shown++;
            }
            launchPanel.Visibility = term == "" && group == groups[^1] ? Visibility.Visible : Visibility.Collapsed;
            empty.Visibility = shown == 0 && launchPanel.Visibility != Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
            fieldScroller.ScrollToHome();
        }
        foreach (string name in groups)
        {
            var b = Btn(name, () => { group = name; search.Clear(); Filter(); });
            b.Padding = new(12, 8, 12, 8); b.Margin = new(0, 0, 6, 0); buttons.Add(b); tabsBar.Children.Add(b);
        }
        search.TextChanged += (_, _) => Filter();
        void CountChanges()
        {
            count.Text = invalid.Count > 0 ? $"Check fields ({invalid.Count})" : changes.Count == 0 ? "" : $"Changed: {changes.Count}";
            count.Foreground = B(invalid.Count > 0 ? "#FFAA91" : changes.Count == 0 ? Dim : Mint);
        }
        void Load()
        {
            try
            {
                fieldsMap = BasicSettings.Fields(BasicSettings.Open(location)); fields.Children.Clear(); changes.Clear(); baselines.Clear(); rows.Clear(); invalid.Clear(); CountChanges();
                string[] first = { "FramerateCap", "SavedQualityLevel", "GraphicsQualityLevel", "Fullscreen", "StartMaximized", "PerformanceStatsVisible", "MouseSensitivity", "MasterVolume" };
                foreach (var (k, el) in fieldsMap.OrderBy(pair => Array.IndexOf(first, pair.Key) is int ix && ix >= 0 ? ix : 99))
                {
                    baselines[k] = el.Value;
                    bool flag = BasicSettings.Flags.ContainsKey(k);
                    string label = flag ? BasicSettings.Flags[k] : BasicSettings.Numbers[k].label;
                    var caption = T(label, 15, Ink); var note = T("", 12, Dim); note.Visibility = Visibility.Collapsed; caption.ToolTip = k; var original = el.Value;
                    var extra = Col(); var slot = new Border { VerticalAlignment = VerticalAlignment.Center };
                    var undo = Symbol("\uE7A7", "Undo change", () => { });
                    undo.Visibility = Visibility.Hidden; undo.Background = B("Transparent");
                    var description = Col(caption, note, extra);
                    description.VerticalAlignment = VerticalAlignment.Center;
                    var line = Lanes((description, 0), (undo, -1), (slot, -1));
                    var card = Pad(line, 0, "Transparent"); card.Margin = new(0); card.Padding = new(12, 12, 14, 12); card.MinHeight = 58; card.CornerRadius = new(0); card.ToolTip = k;
                    card.BorderThickness = new(0, 0, 0, 1); card.BorderBrush = B(Line);
                    void Track(string raw)
                    {
                        if (original == raw) changes.Remove(k); else changes[k] = raw;
                        undo.Visibility = changes.ContainsKey(k) ? Visibility.Visible : Visibility.Hidden;
                        extra.Children.Clear(); invalid.Remove(k);
                        try { BasicSettings.Value(k, raw, el); }
                        catch { invalid.Add(k); extra.Children.Add(T("Value out of range", 12, "#FFAA91")); }
                        if (changes.ContainsKey(k)) extra.Children.Add(T("Previous   " + original, 12, Mint));
                        card.BorderBrush = B(invalid.Contains(k) ? "#FFAA91" : changes.ContainsKey(k) ? Mint : Line);
                        CountChanges();
                    }
                    if (flag)
                    {
                        var box = Check(label, original == "true", v => Track(v ? "true" : "false"));
                        box.Style = (Style)FindResource("Switch"); box.Margin = new(10, 0, 0, 0); box.ToolTip = label;
                        System.Windows.Automation.AutomationProperties.SetName(box, label); slot.Child = box;
                        undo.Click += (_, _) => { box.IsChecked = original == "true"; Track(original); };
                    }
                    else
                    {
                        var rule = BasicSettings.Numbers[k];
                        caption.ToolTip = $"{k}  ({rule.min} – {rule.max})";
                        var input = Box(original, 124, label); input.ToolTip = caption.ToolTip; input.Margin = new(10, 0, 0, 0); input.TextAlignment = TextAlignment.Right;
                        input.TextChanged += (_, _) => Track(input.Text);
                        undo.Click += (_, _) => input.Text = original; slot.Child = input;
                    }
                    rows.Add((Section(k), label + " " + k, card)); fields.Children.Add(card);
                }
                info.Text = ""; Filter();
            }
            catch (Exception e) { info.Text = Error(e); Filter(); }
        }
        void Apply(bool restart, bool restore)
        {
            if (applying) return;
            if (!restore && invalid.Count > 0) { search.Text = invalid.First(); return; }
            Guard(info, async () =>
            {
                var pending = new Dictionary<string, string>(changes); var original = new Dictionary<string, string>(baselines);
                if (!restore) foreach (var (key, val) in pending) BasicSettings.Value(key, val, fieldsMap[key]);
                string? backup = restore ? Directory.GetFiles(Path.GetDirectoryName(location)!, "GlobalBasicSettings_13.xml.ConBlox.*.bak").OrderDescending().FirstOrDefault() ?? throw new Exception("No backups yet") : null;
                var players = Process.GetProcessesByName("RobloxPlayerBeta");
                if (players.Length > 1) throw new Exception("Close the extra Roblox windows");
                if (players.Length > 0 && !restart) throw new Exception("Close Roblox or select Apply and restart");
                if (!restart && !restore && pending.Count == 0) { info.Text = "No changes"; return; }
                long id = place;
                var prompt = restore ? "Restore settings from " + Path.GetFileName(backup) + "?" : $"Changed settings: {pending.Count}.";
                if (restart) prompt += (players.Length > 0 ? "\nThis ends your current session. Confirm in Roblox if prompted." : "") + (id == 0 ? "\nOpen Roblox?" : $"\nOpen place {id}? You might join a different server.");
                if (MessageBox.Show(prompt, "ConBlox", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) { info.Text = "Canceled"; return; }
                applying = true; fields.IsEnabled = false;
                try
                {
                    if (players.Length == 1)
                    {
                        using var player = players[0]; info.Text = "Waiting for Roblox to close…";
                        if (!player.CloseMainWindow()) throw new Exception("Close Roblox Player and try again.");
                        using var limit = new System.Threading.CancellationTokenSource(45000);
                        await player.WaitForExitAsync(limit.Token); await Task.Delay(600);
                    }
                    if (Process.GetProcessesByName("RobloxPlayerBeta").Length != 0) throw new Exception("Player is still running.");
                    if (restore || pending.Count > 0)
                    {
                        if (!restore)
                        {
                            var latest = BasicSettings.Fields(BasicSettings.Open(location));
                            if (pending.Keys.Any(k => !latest.ContainsKey(k))) throw new Exception("The file has changed. Reload settings.");
                            var conflicts = pending.Keys.Where(k => latest[k].Value != original[k] && latest[k].Value != pending[k]).ToArray();
                            if (conflicts.Length > 0 && MessageBox.Show("Roblox changed " + string.Join(", ", conflicts) + ". Apply your changes?", "ConBlox", MessageBoxButton.YesNo) != MessageBoxResult.Yes) { info.Text = "No changes saved"; return; }
                        }
                        BasicSettings.Write(location, restore ? new() : pending, backup); Load(); info.Text = "Saved. Backup created beside the original file.";
                    }
                    if (restart) { BasicSettings.Start(id, launcher.Length > 0 ? launcher : null); info.Text = "Launching    " + chosen.Text; }
                }
                finally { applying = false; fields.IsEnabled = true; }
            });
        }
        Load();
        var choices = Row(Btn("Windows default", () => { launcher = ""; UpdateLauncher(); }), Btn("Detect", () => { launcher = BasicSettings.Launcher() ?? ""; UpdateLauncher(); }),
        Btn("Browse", () => { var d = new OpenFileDialog { Filter = "Launcher|Bloxstrap.exe;Corestrap.exe" }; if (d.ShowDialog() == true && BasicSettings.IsStrap(d.FileName)) { launcher = d.FileName; UpdateLauncher(); } }),
        Btn("Launcher settings", () => { try { if (launcher.Length > 0 && BasicSettings.IsStrap(launcher)) Process.Start(new ProcessStartInfo(launcher, "-menu") { UseShellExecute = true }); else info.Text = "Select Bloxstrap or Corestrap first"; } catch (Exception e) { info.Text = Error(e); } }));
        launchPanel.Children.Add(Pad(Col(T("Bloxstrap  /  Corestrap", 18, Ink, true), chosen, choices,
            T("", 1))));
        launchPanel.Children.Add(Pad(Col(T("Backup", 17, Ink, true),

            Row(Btn("Restore latest backup", () => Apply(false, true))))));
        var refresh = Symbol("\uE72C", "Reload settings", () =>
        {
            if (applying) return;
            if (changes.Count == 0 || MessageBox.Show("Discard your changes and reload settings?", "ConBlox", MessageBoxButton.YesNo) == MessageBoxResult.Yes) Load();
        });
        info.Foreground = B(Dim);
        var hint = Row(Glyph("\uE721", 15), T("  Search settings", 14, Dim)); hint.IsHitTestVisible = false; hint.VerticalAlignment = VerticalAlignment.Center; hint.Margin = new(13, 0, 0, 0);
        search.TextChanged += (_, _) => hint.Visibility = search.Text.Length == 0 && !search.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
        search.GotKeyboardFocus += (_, _) => hint.Visibility = Visibility.Collapsed;
        search.LostKeyboardFocus += (_, _) => hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var query = new Grid(); query.Children.Add(search); query.Children.Add(hint);
        search.Margin = new(0); search.Height = 38; refresh.Height = 38; refresh.Width = 40; refresh.Margin = new(12, 0, 0, 0);
        var toolbar = Top(refresh, query, Dock.Right);
        var actions = Row(Btn("Save", () => Apply(false, false)), Btn("Apply and restart", () => Apply(true, false), true));
        actions.HorizontalAlignment = HorizontalAlignment.Right;
        var footer = Col(Rule(), info, Top(actions, count, Dock.Right)); footer.Margin = new(0, 4, 0, 0);
        info.TextWrapping = TextWrapping.Wrap;
        info.SetBinding(VisibilityProperty, new System.Windows.Data.Binding("Text.Length") { Source = info, Converter = new NonEmpty() });
        tabsBar.Margin = new(0, 16, 0, 10);
        var header = Col(toolbar, tabsBar);
        return Top(footer, Top(header, fieldScroller), Dock.Bottom);
    }
}


