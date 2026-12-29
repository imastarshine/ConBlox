using System.Windows.Controls.Primitives;
partial class Shell
{
    void TestTimerHud()
    {
        static IEnumerable<T> Children<T>(DependencyObject root)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is T match) yield return match;
                foreach (var nested in Children<T>(child)) yield return nested;
            }
        }
        void Click(DependencyObject container, string caption) => Children<Button>(container).First(b => Equals(b.Content, caption)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var timer = tiles[9]; var failures = new List<string>();
        void Expect(bool condition, string message) { if (!condition) failures.Add(message); }
        bool Matches(double x, double y, double w, double h) => Math.Round(Canvas.GetLeft(timer.Host)) == x && Math.Round(Canvas.GetTop(timer.Host)) == y && timer.Host.Width == w && timer.Host.Height == h;
        OpenHud(timer.Page); Position(timer, 551, 293, 260, 27, false); HudProperties(timer); UpdateLayout();
        var boxes = Children<TextBox>(popup).Take(4).ToList();
        var move = (Thumb)timer.Handles.Children[0];
        move.RaiseEvent(new DragDeltaEventArgs(-537, -224) { RoutedEvent = Thumb.DragDeltaEvent });
        UpdateLayout();
        Expect(boxes[0].Text == "14" && boxes[1].Text == "69", "stale coordinates after drag");
        Click(popup, "Apply"); Expect(Matches(14, 69, 260, 27), "Apply moved timer");
        HudProperties(timer); UpdateLayout();
        var grip = Children<Thumb>(popup).FirstOrDefault(t => t.Cursor == Cursors.SizeAll);
        Expect(grip != null, "missing movable properties header");
        if (grip != null)
        {
            var start = popup.TranslatePoint(new Point(), stage);
            grip.RaiseEvent(new DragDeltaEventArgs(-70, 24) { RoutedEvent = Thumb.DragDeltaEvent }); UpdateLayout();
            Expect(popup.TranslatePoint(new Point(), stage) != start, "properties did not move");
        }
        Width = 800; Height = 445; UpdateLayout();
        var lowGrip = Children<Thumb>(popup).FirstOrDefault(t => t.Cursor == Cursors.SizeAll);
        lowGrip?.RaiseEvent(new DragDeltaEventArgs(-500, 900) { RoutedEvent = Thumb.DragDeltaEvent }); UpdateLayout();
        Expect(popup.TranslatePoint(new Point(0, popup.ActualHeight), stage).Y <= hudBar.TranslatePoint(new Point(), stage).Y, "properties cover Done");
        Width = 1200; Height = 740; UpdateLayout();
        Position(timer, 15, 71, 222, 31, false);
        var watch = Stopwatch.StartNew(); Click(hudBar, "Done  (Save & exit)"); watch.Stop();
        File.WriteAllText("hud-test.log", $"Done {watch.Elapsed.TotalMilliseconds:F2} ms\n");
        Expect(!designing && !editing, "Done left overlay active");
        Restore(); LoadLayout(); UpdateLayout();
        Expect(timer.Page.Pinned && Matches(15, 71, 222, 31), "Done reverted size or position on reload");
        OpenHud(timer.Page); HudProperties(timer); Position(timer, 100, 100, 340, 50, false);
        Click(hudBar, "Cancel"); Expect(Matches(15, 71, 222, 31), "Cancel lost last save");
        OpenHud(timer.Page); HudProperties(timer); UpdateLayout();
        var sizes = Children<TextBox>(popup).Take(4).ToList();
        sizes[2].Text = "260"; sizes[3].Text = "27";
        move.RaiseEvent(new DragDeltaEventArgs(-1, -2) { RoutedEvent = Thumb.DragDeltaEvent });
        Click(hudBar, "Save to menu"); LoadLayout(); UpdateLayout();
        Expect(editing && !designing && Matches(14, 69, 260, 27), "numeric edits followed by dragging and Save to menu");
        OpenHud(pages[4]); HudProperties(tiles[4]); UpdateLayout();
        var tileRect = new Rect(tiles[4].Host.TranslatePoint(new Point(), stage), tiles[4].Host.RenderSize);
        var panelRect = new Rect(popup.TranslatePoint(new Point(), stage), popup.RenderSize);
        Expect(!panelRect.IntersectsWith(tileRect), "timer properties position covered Performance");
        ClosePopup(); FinishHud(false);
        timer.Page.Pinned = false; SaveState(timer.Page);
        if (failures.Count > 0) throw new Exception(string.Join(", ", failures));
    }
}
