// Decorative voxel landscape. Pure WPF drawing, no texture downloads.
class Island : FrameworkElement
{
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.PushTransform(new ScaleTransform(ActualWidth / 380, ActualHeight / 220));
        void Face(string color, params Point[] points)
        {
            var shape = new StreamGeometry();
            using (var g = shape.Open()) { g.BeginFigure(points[0], true, true); g.PolyLineTo(points.Skip(1).ToArray(), true, false); }
            shape.Freeze(); dc.DrawGeometry(B(color), null, shape);
        }
        void Box(double x, double y, double size, double height, string top, string left, string right)
        {
            double h = size * .48;
            Point a = new(x - size, y), b = new(x, y + h), c = new(x + size, y);
            Face(left, a, b, new(x, y + h + height), new(x - size, y + height));
            Face(right, b, c, new(x + size, y + height), new(x, y + h + height));
            Face(top, a, new(x, y - h), c, b);
        }
        void Tree(double x, double y, double s)
        {
            Box(x, y - 14 * s, 4 * s, 14 * s, "#826566", "#624F58", "#392E43");
            for (int j = 0; j < 3; j++) Box(x, y - (28 + 11 * j) * s, (17 - 4 * j) * s, (14 - j) * s, j == 2 ? "#8AF4C4" : "#3DCAA2", j == 2 ? "#3DCAA2" : "#1AA584", j == 2 ? "#179681" : "#11736A");
        }
        void Rock(double x, double y, double s)
        {
            Box(x, y + 21 * s, 21 * s, 9 * s, "#4A556A", "#41445D", "#302F4B");
            Box(x, y + 9 * s, 34 * s, 16 * s, "#75849A", "#505472", "#383C5E");
            Box(x, y, 36 * s, 10 * s, "#72E2AE", "#42B49A", "#27857F");
        }
        var rand = new Random(14);
        for (int i = 0; i < 80; i++) { double x = rand.Next(52, 380), y = rand.Next(6, 215); double r = rand.NextDouble() * 1.25; dc.DrawEllipse(B("#70E6FFF9"), null, new(x, y), r, r); }
        for (int i = 0; i < 8; i++)
        {
            int y = 146 + i * 15; dc.DrawLine(new Pen(B("#1437DCAC"), 1), new(60, y), new(360, y - 130));
            dc.DrawLine(new Pen(B("#1237DCAC"), 1), new(120 + i * 38, 130), new(330 + i * 38, 220));
        }
        dc.DrawEllipse(B("#134AD6BF"), null, new(217, 107), 98, 98);
        dc.DrawEllipse(B("#184AD6BF"), null, new(217, 107), 79, 79);
        dc.DrawEllipse(new LinearGradientBrush(Color.FromRgb(151, 252, 205), Color.FromRgb(31, 130, 134), 90), null, new(217, 107), 65, 65);
        Rock(331, 77, .53); Tree(332, 77, .55);
        Rock(87, 92, .42);
        Rock(211, 138, 2.38);
        Box(211, 121, 84, 17, "#77E8B2", "#40B795", "#247B77");
        Box(180, 105, 42, 17, "#9EF5BC", "#64CBA2", "#339E81");
        Tree(171, 103, 1.24); Tree(193, 103, .74);
        Tree(263, 120, .95); Tree(247, 133, .6);
        Box(213, 129, 19, 4, "#C5FFE1", "#75CEBD", "#45968A");
        Box(213, 124, 13, 5, "#F5F9DA", "#ABBFB3", "#6D8996");
        dc.DrawRectangle(B("#F5F9DA"), null, new(211, 56, 3, 68));
        Face("#FFAB77", new(214, 56), new(246, 62), new(214, 76));
        Box(153, 143, 9, 10, "#BEF7A4", "#95D576", "#5BAB64");
        Rock(83, 156, .67); Tree(83, 154, .54);
        Box(308, 166, 10, 10, "#C5BAFF", "#8C83E5", "#5B60AE");
        Box(121, 53, 7, 8, "#C5BAFF", "#8C83E5", "#5B60AE");
        Box(114, 185, 5, 6, "#F8D794", "#F8A35B", "#C77643");
        dc.Pop();
    }
}
