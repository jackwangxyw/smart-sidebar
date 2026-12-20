using System.Windows;
using System.Windows.Media;

namespace SmartSidebar;

/// <summary>Draws the black body and the blank icon slots.</summary>
sealed class BodyView : FrameworkElement
{
    static readonly Pen Ring = Frozen(new Pen(Frozen(new SolidColorBrush(Color.FromRgb(0x32, 0x33, 0x35))), 5.4));
    readonly DrawingVisual visual = new();

    public BodyView() => AddVisualChild(visual);
    protected override int VisualChildrenCount => 1;
    protected override Visual GetVisualChild(int index) => visual;

    /// <param name="above">How much of the screen is above this window.</param>
    public void Draw(Motion m, Side side, double width, double above)
    {
        double X(double u) => side == Side.Right ? width - u : u;
        var shape = new StreamGeometry();
        using (var context = shape.Open()) m.Outline(X, new PathWriter(context, above));
        shape.Freeze();

        using var dc = visual.RenderOpen();
        dc.DrawGeometry(Brushes.Black, null, shape);
        if (m.Items.All(i => i.Show.X < 0.01)) return;
        dc.PushClip(shape);
        foreach (var it in m.Items)
        {
            double show = Math.Clamp(it.Show.X, 0, 1), r = 19 * (0.6 + 0.4 * show) * it.Size.X;
            dc.PushOpacity(show);
            dc.DrawEllipse(null, Ring, new(X(Motion.Strip / 2), it.Y.X - above), r, r);
            dc.Pop();
        }
        dc.Pop();
    }

    static T Frozen<T>(T x) where T : Freezable { x.Freeze(); return x; }

    readonly struct PathWriter(StreamGeometryContext c, double above) : IPath
    {
        public void Move(double x, double y) => c.BeginFigure(new(x, y - above), true, true);
        public void Line(double x, double y) => c.LineTo(new(x, y - above), false, false);
        public void Curve(double x1, double y1, double x2, double y2, double x, double y) => c.BezierTo(new(x1, y1 - above), new(x2, y2 - above), new(x, y - above), false, false);
        public void Close() { }
    }
}
