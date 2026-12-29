partial class Shell
{
    readonly Viewbox dockBox;
    int space = Read("density", 10), iconSize = Read("icons", 20);
    string dockSide = Get("dockAlign", "Center");
    readonly List<Pane> order = new();
    Button hudButton = null!;
    void RenderDock()
    {
        dock.Children.Clear(); dock.Children.Add(hudButton);
        dockBox.HorizontalAlignment = dockSide switch { "Left" => HorizontalAlignment.Left, "Right" => HorizontalAlignment.Right, _ => HorizontalAlignment.Center };
        foreach (var p in order)
        {
            if (p.Name == "Performance" || p.Name == "Roblox settings") dock.Children.Add(new Border { Width = 1, Height = 20, Background = B(Line), Margin = new(6, 0, 6, 0) });
            dock.Children.Add(p.Nav); p.Nav.Width = iconSize + 18; p.Nav.Height = iconSize + 16;
            ((TextBlock)p.Nav.Content).FontSize = iconSize;
            if (p.Name != "Browser") p.Holder.Padding = new(space + 2, space, space + 2, space + 2);
        }
    }
    void ConfigureDock()
    {
        hudButton = (Button)dock.Children[0];
        foreach (var n in Read("toolbarOrder", Array.Empty<string>()))
        {
            var match = pages.FirstOrDefault(p => p.Name == n);
            if (match != null && !order.Contains(match)) order.Add(match);
        }
        foreach (var p in pages)
        {
            if (!order.Contains(p)) order.Add(p);
            void Move(int i)
            {
                order.Remove(p); order.Insert(Math.Clamp(i, 0, order.Count), p); Save("toolbarOrder", order.Select(v => v.Name).ToArray()); RenderDock();
            }
            var menu = new ContextMenu();
            void ActionItem(string title, Action run) { var item = new MenuItem { Header = title }; item.Click += (_, _) => run(); menu.Items.Add(item); }
            ActionItem("Move left", () => Move(order.IndexOf(p) - 1)); ActionItem("Move right", () => Move(order.IndexOf(p) + 1));
            if (tiles.Any(t => t.Page == p)) ActionItem("Edit HUD", () => OpenHud(p));
            p.Nav.ContextMenu = menu;
            Point? down = null;
            p.Nav.PreviewMouseLeftButtonDown += (_, e) => down = e.GetPosition(dock);
            p.Nav.PreviewMouseMove += (_, e) =>
            {
                if (down == null || e.LeftButton != MouseButtonState.Pressed || !p.Nav.IsMouseCaptured) return;
                var point = e.GetPosition(dock);
                if (Math.Abs(point.X - down.Value.X) < 12) return;
                var targetIndex = order.FindIndex(v => v.Nav.IsVisible && point.X < v.Nav.TranslatePoint(new Point(v.Nav.ActualWidth / 2, 0), dock).X);
                if (targetIndex < 0) targetIndex = order.Count;
                if (targetIndex > order.IndexOf(p)) targetIndex--;
                if (targetIndex == order.IndexOf(p)) return;
                p.Nav.ReleaseMouseCapture(); down = null; Move(targetIndex);
            };
        }
        RenderDock();
    }
    FrameworkElement ToolbarOptions()
    {
        var density = Row(T("Spacing")); foreach (var (label, x) in new[] { ("Tight", 5), ("Compact", 10), ("Roomy", 16) })
            density.Children.Add(Btn(label, () => { space = x; Save("density", space); RenderDock(); }));
        var alignment = Row(T("Position")); foreach (var side in new[] { "Left", "Center", "Right" }) alignment.Children.Add(Btn(side, () => { dockSide = side; Put("dockAlign", side); RenderDock(); }));
        var sizes = Row(T("Icon size")); foreach (int n in new[] { 16, 20, 24, 28 }) sizes.Children.Add(Btn(n.ToString(), () => { iconSize = n; Save("icons", n); RenderDock(); }));
        return Col(Rule(), density, alignment, sizes);
    }
}
