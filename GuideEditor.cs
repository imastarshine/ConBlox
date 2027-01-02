using Microsoft.Win32;

partial class Shell
{
    void EditGuide(GuideFile? source, GuideEntry? original)
    {
        guideMessage.Text = "";
        var title = Box(source?.Title ?? "", double.NaN, "Guide title"); title.MaxLength = 80;
        var id = Box("", double.NaN, "Place ID"); id.MaxLength = 19;
        static string Number(long n) => n == 0 ? "" : n.ToString();
        id.Text = Number(source?.PlaceId ?? place);
        var blocks = source?.Blocks.ToList() ?? new List<GuideBlock> { new("tip", "") };
        var rows = Col();
        var scroll = Scroll(Col(T("Title", 12, Dim), title, T("Place ID  ·  blank for all games", 12, Dim),
            Lanes((id, 0), (Btn("Current game", () => { if (place != 0) id.Text = Number(place); else guideMessage.Text = "Choose a game first."; }), -1),
                (Btn("All games", id.Clear), -1)), rows));
        scroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;

        GuideFile Build()
        {
            long targetId = 0;
            if (id.Text.Trim() != "" && (!long.TryParse(id.Text.Trim(), out targetId) || targetId <= 0))
                throw new InvalidDataException("Enter a positive Place ID or leave it blank for all games.");
            var file = new GuideFile(1, title.Text.Trim(), targetId, blocks);
            file.Validate();
            return file;
        }

        void RenderRows()
        {
            rows.Children.Clear();
            for (int i = 0; i < blocks.Count; i++)
            {
                int at = i;
                var block = blocks[at];
                void Move(int to)
                {
                    if (to < 0 || to >= blocks.Count) return;
                    (blocks[at], blocks[to]) = (blocks[to], blocks[at]);
                    RenderRows();
                    ((FrameworkElement)rows.Children[to]).BringIntoView();
                }
                var up = IconButton("\uE70E", "Move block up", () => Move(at - 1)); up.IsEnabled = i > 0;
                var down = IconButton("\uE70D", "Move block down", () => Move(at + 1)); down.IsEnabled = i < blocks.Count - 1;
                var label = block.Kind switch { "image" => "Image · optional caption", "heading" => "Heading", "task" => "Task", _ => "Tip" };
                var input = Box(block.Text, double.NaN, label); input.MaxLength = 2000;
                input.TextWrapping = TextWrapping.Wrap; input.AcceptsReturn = true; input.MaxLines = 6;
                input.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
                input.TextChanged += (_, _) => blocks[at] = block with { Text = input.Text };
                var remove = IconButton("\uE74D", "Remove block", () => { blocks.RemoveAt(at); RenderRows(); });
                var tools = Lanes((T(label, 13, Mint, true), 0), (up, -1), (down, -1), (remove, -1));
                var group = Col(tools);
                if (block.Preview != null)
                {
                    group.Children.Add(new Image { Source = block.Preview, MaxHeight = 120 });
                    group.Children.Add(T("Exports include the original image and its metadata.", 12, Dim));
                }
                group.Children.Add(input);
                rows.Children.Add(Pad(group, 8, Card));
            }
        }

        void AddBlock(string kind)
        {
            try
            {
                if (blocks.Count >= GuideFile.MaxBlocks) throw new InvalidDataException("A guide can have up to 40 blocks.");
                var block = new GuideBlock(kind, "");
                if (kind == "image")
                {
                    var existing = blocks.Where(b => b.Kind == "image").ToArray();
                    if (existing.Length >= GuideFile.MaxImages) throw new InvalidDataException("Use up to 4 images per page.");
                    var file = new OpenFileDialog { Filter = "PNG or JPEG|*.png;*.jpg;*.jpeg", Title = "Embed image in guide" };
                    if (file.ShowDialog(this) != true) return;
                    block = PageImage.FromDisk(file.FileName);
                    if (existing.Sum(b => b.Image!.Length) + block.Image!.Length > 6 * 1024 * 1024)
                        throw new InvalidDataException("Use up to 6 MB of images per page.");
                }
                blocks.Add(block); RenderRows(); scroll.ScrollToEnd(); guideMessage.Text = "";
                rows.Children[^1].MoveFocus(new TraversalRequest(FocusNavigationDirection.Last));
            }
            catch (Exception ex) { guideMessage.Text = Error(ex); }
        }

        void Cancel() { guideMessage.Text = ""; guideHost.Child = guideReader; }
        void Commit()
        {
            try { SaveGuide(Build(), original); }
            catch (Exception ex) { guideMessage.Text = Error(ex); }
        }

        var add = Row(Btn("+ Heading", () => AddBlock("heading")), Btn("+ Tip", () => AddBlock("tip")),
            Btn("+ Task", () => AddBlock("task")), Btn("+ Image", () => AddBlock("image")));
        var editor = Top(add, scroll, Dock.Bottom);
        var body = new Border { Child = editor };
        var preview = Btn("Preview", () => { });
        preview.Click += (_, _) =>
        {
            guideMessage.Text = "";
            if (body.Child != editor) { body.Child = editor; preview.Content = "Preview"; return; }
            try
            {
                body.Child = new ScrollViewer { Content = GuideContent(Build(), false), VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
                preview.Content = "Back to edit";
            }
            catch (Exception ex) { guideMessage.Text = Error(ex); }
        };
        var buttons = Row(Btn("Save", Commit, true), preview, Btn("Cancel", Cancel));
        guideHost.Child = Top(Lanes((T(original == null ? "New guide" : "Edit guide", 16, Ink, true), 0), (buttons, -1)), body);
        RenderRows(); Dispatcher.InvokeAsync(() => { if (title.IsVisible) title.Focus(); }, DispatcherPriority.Loaded);
    }
}
