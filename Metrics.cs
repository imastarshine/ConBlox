using System.Runtime.InteropServices;
using System.Globalization;
using System.IO.Pipes;
class Metrics : IDisposable
{
    [DllImport("kernel32")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Memory data);
    [StructLayout(LayoutKind.Sequential)] struct Memory { public uint Length, Load; public ulong Total, Free, A, B, C, D, E; }
    ulong last, total;
    public uint MemoryLoad;
    public string CPU = "—", RAM = "—", GPU = "—", VRAM = "—", fps = "—", low = "—", ms = "—";
    public string Info = "Waiting for Roblox Player";
    Process? pm;
    readonly List<(long stamp, double duration, string chain)> frames = new();
    readonly List<PerformanceCounter> gpu = new(), mem = new();
    long refresh;
    volatile bool busy;
    long nextDiscovery;
    public void Computer()
    {
        if (GetSystemTimes(out var idle, out var k, out var u))
        {
            if (total != 0 && k + u > total) CPU = $"{100 - 100.0 * (idle - last) / (k + u - total):F0}%";
            total = k + u; last = idle;
        }
        var m = new Memory { Length = (uint)Marshal.SizeOf<Memory>() };
        if (GlobalMemoryStatusEx(ref m)) { MemoryLoad = m.Load; RAM = $"{(m.Total - m.Free) / 1073741824d:F1} / {m.Total / 1073741824d:F1} GB"; }
        if (!busy && Environment.TickCount64 >= refresh)
        {
            busy = true; _ = Task.Run(() =>
            {
                try
                {
                    if (Environment.TickCount64 >= nextDiscovery)
                    {
                        nextDiscovery = Environment.TickCount64 + 30000;
                        foreach (var counter in gpu.Concat(mem)) counter.Dispose();
                        gpu.Clear(); mem.Clear();
                        foreach (var s in new PerformanceCounterCategory("GPU Engine").GetInstanceNames().Where(x => x.EndsWith("engtype_3D")))
                        {
                            var c = new PerformanceCounter("GPU Engine", "Utilization Percentage", s, true); gpu.Add(c); c.NextValue();
                        }
                        foreach (var s in new PerformanceCounterCategory("GPU Adapter Memory").GetInstanceNames()) mem.Add(new("GPU Adapter Memory", "Dedicated Usage", s, true));
                    }
                    else if (gpu.Count > 0)
                    {
                        GPU = $"{Math.Min(100, gpu.GroupBy(c => Regex.Replace(c.InstanceName, @"^pid_\d+_", "")).Max(g => g.Sum(c => c.NextValue()))):F0}%";
                        if (mem.Count > 0) VRAM = $"{mem.Sum(c => c.NextValue()) / 1073741824:F2} GB";
                    }
                }
                catch { refresh = Environment.TickCount64 + 30000; GPU = VRAM = "—"; foreach (var c in gpu.Concat(mem)) c.Dispose(); gpu.Clear(); mem.Clear(); }
                finally { busy = false; }
            });
        }
    }
    public static bool Frame(string line, int index, out double value)
    {
        var fields = line.Split(','); value = 0;
        return index >= 0 && index < fields.Length && double.TryParse(fields[index], NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value > 0 && value < 60000;
    }
    NamedPipeServerStream? pipe;
    public void Start(int pid, bool elevate = false)
    {
        nextDiscovery = 0;
        if (pipe != null && pm is { HasExited: false } && pid != 0) { Info = "Capture is already running"; return; }
        Dispose(); if (pid == 0) return;
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "tools", "PresentMon.exe");
            if (!File.Exists(path)) { Info = "PresentMon not found"; return; }
            var p = new Process { StartInfo = new(path, $"--process_id {pid} --session_name ConBlox_{Environment.ProcessId} --v1_metrics --output_stdout --no_console_stats --no_track_input --no_track_gpu --terminate_on_proc_exit") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true } };
            int index = -1, chain = -1;
            void Receive(string line)
            {
                if (p != pm) return;
                if (index < 0) { var cols = line.Split(','); index = Array.FindIndex(cols, x => x.Equals("MsBetweenPresents", StringComparison.OrdinalIgnoreCase)); chain = Array.IndexOf(cols, "SwapChainAddress"); return; }
                if (Frame(line, index, out var v)) lock (frames) { if (frames.Count < 20000) frames.Add((Environment.TickCount64, v, chain >= 0 ? line.Split(',').ElementAtOrDefault(chain) ?? "" : "")); }
            }
            if (elevate)
            {
                using var file = File.OpenRead(path);
                if (Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)) != "809C339627136CB618B1C702A330045614D90BED42A9A4C74F0D817D8142845A") throw new Exception("PresentMon verification failed");
                var name = "ConBlox-" + Guid.NewGuid().ToString("N") + ".csv";
                pipe = new NamedPipeServerStream(name, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                p.StartInfo = new ProcessStartInfo(path, p.StartInfo.Arguments.Replace("--output_stdout", @"--output_file \\.\pipe\" + name))
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                p.Start(); pm = p; Info = "Waiting for ETW";
                var input = pipe;
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await input.WaitForConnectionAsync(); using var reader = new StreamReader(input);
                        while (await reader.ReadLineAsync() is { } line) Receive(line);
                    }
                    catch (Exception) { if (pm == p) Info = "Frame stream stopped"; }
                });
                return;
            }
            p.OutputDataReceived += (_, e) => { if (e.Data != null) Receive(e.Data); };
            p.ErrorDataReceived += (_, e) => { if (pm == p && e.Data?.Contains("denied", StringComparison.OrdinalIgnoreCase) == true) Info = "ETW unavailable"; };
            p.Start(); pm = p; Info = "Waiting for PresentMon"; p.BeginOutputReadLine(); p.BeginErrorReadLine();
        }
        catch (Exception e) { pipe?.Dispose(); pipe = null; Info = Error(e); }
    }
    public double Update()
    {
        lock (frames)
        {
            frames.RemoveAll(x => x.stamp < Environment.TickCount64 - 5000);
            var group = frames.GroupBy(f => f.chain).MaxBy(g => g.Count());
            if (group == null || group.Last().stamp < Environment.TickCount64 - 1500) { fps = low = ms = "—"; if (pm != null) Info = pm.HasExited ? "PresentMon stopped. Check ETW permissions." : "Waiting for frames"; return 0; }
            var recent = group.Where(f => f.stamp >= group.Last().stamp - 1000).Select(f => f.duration).ToArray();
            double avg = recent.Average(); fps = $"{1000 / avg:F0}"; ms = $"{avg:F1} ms";
            low = group.Count() < 100 ? "—" : $"{1000 / group.Select(f => f.duration).OrderDescending().Take((int)Math.Ceiling(group.Count() * .01)).Average():F0}";
            Info = "PresentMon    1% low over 5 s"; return recent.Max();
        }
    }
    public void Dispose()
    {
        try
        {
            if (pm != null && !pm.HasExited && pipe == null)
            {
                using var stop = Process.Start(new ProcessStartInfo(pm.StartInfo.FileName, $"--session_name ConBlox_{Environment.ProcessId} --terminate_existing_session") { UseShellExecute = false, CreateNoWindow = true });
                if (!pm.WaitForExit(900)) pm.Kill();
            }
        }
        catch { }
        pipe?.Dispose(); pipe = null; pm?.Dispose(); pm = null; lock (frames) frames.Clear(); Info = "Waiting for Roblox Player";
    }
}
partial class Shell
{
    readonly Metrics metrics = new();
    readonly TextBlock hud = T("", 17, Mint, true), statusHud = T("", 12, Dim);
    Action refreshMonitor = () => { };
    bool showGraph = Read("plot", true);
    readonly TextBlock fpsNumber = T("", 23, Mint, true), frameTime = T("", 23, Ink, true), lowNumber = T("", 23, Ink, true);
    readonly List<Action> meterUpdates = new();
    readonly System.Windows.Shapes.Polyline curve = new() { Stroke = B(Mint), StrokeThickness = 1.6 };
    readonly Queue<double> peaks = new();
    readonly TextBox pattern = Box(Get("pattern", "FPS  {fps}      {ms}\n1%   {low}\nGPU  {gpu}   {vram}\nCPU  {cpu}\nRAM  {ram}\n\n{game}\nOnline  {online}\nFriends  {friends}\nBadges  {badges}\nSession  {time}"));
    readonly Border graph = Pad(new Grid(), 5);
    string friends = "—", badgeCount = "—", gameName = "No game selected", online = "—", rating = "—", nick = "—";
    string Duration => pid == 0 ? "—" : (DateTime.Now - started).ToString(@"hh\:mm\:ss");
    FrameworkElement MonitorPage()
    {
        hud.FontFamily = new("Cascadia Mono, Consolas"); hud.FontSize = Read("font", 17);
        var chart = new Canvas { ClipToBounds = true, Height = 56, Children = { curve } };
        graph.Child = chart; graph.Padding = new(0); graph.Background = Brushes.Transparent;
        curve.StrokeThickness = 1.5;
        var plotToggle = Check("Frame time chart", showGraph, v => { Save("plot", v); showGraph = v; RenderHud(); });
        var capture = Row(Btn("Retry", () => metrics.Start(pid)), Btn("Enable ETW", () =>
        {
            if (pid == 0) { MessageBox.Show("Start Roblox Player first."); return; }
            if (MessageBox.Show("Allow Intel PresentMon to run as administrator until Roblox exits?", "FPS capture", MessageBoxButton.OKCancel) == MessageBoxResult.OK) metrics.Start(pid, true);
        }));
        var readings = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
        foreach (var (name, value) in new[] { ("FPS", fpsNumber), ("1% low", lowNumber), ("Frame time", frameTime) })
        {
            value.Height = 38; value.Margin = new(0); value.TextWrapping = TextWrapping.NoWrap;
            var caption = T(name, 12, Dim); caption.Margin = new(0);
            readings.Children.Add(Col(caption, value));
        }
        var system = Col();
        void Meter(string name, Func<string> read, bool percent = false)
        {
            var val = T("", 14, Ink, true); val.Margin = new(0);
            var track = new Grid { Height = 4, Margin = new(10, 0, 16, 0), Background = B(Line) };
            var fill = new Border { Background = B(Mint), HorizontalAlignment = HorizontalAlignment.Left };
            track.Children.Add(fill);
            var line = Lanes((T(name, 14, Dim), 52), (track, 0), (val, -1));
            line.Height = 33; system.Children.Add(line);
            meterUpdates.Add(() =>
            {
                val.Text = read();
                bool valid = double.TryParse(val.Text.TrimEnd('%'), out double n);
                if (name == "RAM") { n = metrics.MemoryLoad; valid = val.Text != "—"; }
                track.Visibility = percent && valid ? Visibility.Visible : Visibility.Hidden;
                fill.Width = track.ActualWidth * Math.Clamp(n / 100, 0, 1);
            });
        }
        Meter("CPU", () => metrics.CPU, true); Meter("GPU", () => metrics.GPU, true);
        Meter("RAM", () => metrics.RAM, true); Meter("VRAM", () => metrics.VRAM);
        var live = Col(readings, Rule(), system);
        bool configuring = false;
        var options = Col(Btn("Edit performance HUD", () => { OpenHud(pages[4]); HudProperties(tiles[4]); }), plotToggle, Rule(), T("Frame capture", 15, Ink, true), capture);
        var gear = IconButton("\uE713", "Capture settings", () => { configuring = !configuring; refreshMonitor(); });
        var footer = Top(gear, statusHud, Dock.Right);
        footer.Margin = new(0, 8, 0, 0);
        var body = Col(live, graph, options);
        body.MaxWidth = 640;
        refreshMonitor = () =>
        {
            bool edit = optionsOpen = editing && configuring;
            if (!editing) configuring = false;
            live.Visibility = !edit ? Visibility.Visible : Visibility.Collapsed;
            options.Visibility = edit ? Visibility.Visible : Visibility.Collapsed;
            footer.Visibility = editing ? Visibility.Visible : Visibility.Collapsed;
            gear.Content = Glyph(edit ? "\uE73E" : "\uE713", 16, edit ? Mint : Ink);
            gear.ToolTip = edit ? "Done" : "Customize HUD and capture";
            graph.Visibility = !edit && showGraph && peaks.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        };
        var scroll = Scroll(body); scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        gear.Click += (_, _) => { ArrangePanels(); scroll.ScrollToHome(); };
        pattern.TextChanged += (_, _) => RenderHud();
        var view = Top(footer, scroll, Dock.Bottom); view.MaxWidth = 640;
        RenderHud(); return view;
    }
    void RenderHud()
    {
        double peak = metrics.Update();
        if (peak <= 0) peaks.Clear();
        else { peaks.Enqueue(peak); if (peaks.Count > 100) peaks.Dequeue(); }
        var points = new PointCollection(); int i = 100 - peaks.Count;
        foreach (var n in peaks) points.Add(new(i++ * graph.ActualWidth / 99, 55 - Math.Min(n, 50) * 1.08));
        curve.Points = points;
        statusHud.Text = metrics.Info;

        fpsNumber.Text = metrics.fps; lowNumber.Text = metrics.low; frameTime.Text = metrics.ms;
        foreach (var update in meterUpdates) update();
        graph.Visibility = !(editing && optionsOpen) && showGraph && peaks.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
    }
    bool optionsOpen;
    string Expand(string template)
    {
        return template.Replace("{fps}", metrics.fps).Replace("{ms}", metrics.ms).Replace("{low}", metrics.low).Replace("{cpu}", metrics.CPU).Replace("{ram}", metrics.RAM).Replace("{gpu}", metrics.GPU).Replace("{vram}", metrics.VRAM).Replace("{game}", gameName).Replace("{online}", online).Replace("{rating}", rating).Replace("{friends}", friends).Replace("{badges}", badgeCount).Replace("{time}", Duration).Replace("{clock}", DateTime.Now.ToString("HH:mm")).Replace("{place}", place.ToString()).Replace("{name}", nick);
    }
}

