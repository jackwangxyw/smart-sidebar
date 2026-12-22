using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace SmartSidebar;

/// <summary>One icon of the strip.</summary>
sealed class StripIcon : Tap
{
    readonly TranslateTransform move = new();
    readonly ScaleTransform size = new();
    readonly Grid face = new() { Width = 44, Height = 44, RenderTransformOrigin = new(0.5, 0.5) };
    readonly Ring? ring;
    readonly TextBlock caption = Ui.Text(14, 16, Ui.Medium, Ui.Ink).Tabular();
    readonly Picture? picture;

    public StripIcon(string name, string? icon, Color accent, bool disc = false) : base(pressed: 1)
    {
        (Width, Height) = (Motion.Strip, 86);
        this.Named(name);
        RenderTransform = new TransformGroup { Children = { size, move } };
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (icon == null) face.Children.Add(picture = new Picture { Radius = 14 });
        else
        {
            if (disc) face.Children.Add(new Border { CornerRadius = new(22), Background = Ui.Disc });
            else face.Children.Add(ring = new Ring(accent));
            face.Children.Add(new Icon(icon, 19) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            caption.Margin = new(0, 7, 0, 0);
            caption.HorizontalAlignment = HorizontalAlignment.Center;
        }
        stack.Children.Add(face);
        if (icon != null) stack.Children.Add(caption);
        Child = stack;
        Opacity = 0;
    }

    public double Percent { set => ring!.Percent = value; }
    public string Caption { set => caption.Text = value; }
    public ImageSource? Image { set => picture!.Image = value; }

    /// <summary>Grows and shrinks four times, for a timer that ends while the strip is open.</summary>
    public void Throb()
    {
        var beat = new DoubleAnimation(1, 1.22, TimeSpan.FromMilliseconds(210))
        {
            AutoReverse = true, RepeatBehavior = new(4), FillBehavior = FillBehavior.Stop,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        var scale = new ScaleTransform();
        face.RenderTransform = scale;
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, beat);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, beat);
    }

    public void Place(Item item, double left)
    {
        double shown = Math.Clamp(item.Show.X, 0, 1);
        var visible = shown > 0.005 ? Visibility.Visible : Visibility.Hidden;
        if (Visibility != visible) Visibility = visible;
        IsHitTestVisible = item.Show.Target == 1;
        if (visible == Visibility.Hidden) return;
        Opacity = shown;
        size.ScaleX = size.ScaleY = (0.6 + 0.4 * shown) * item.Size.X;
        (move.X, move.Y) = (left, item.Y.X - 43);
    }
}

/// <summary>Everything on the screen: the black body with its pill, the strip's icons, the panels and the gear.</summary>
sealed class SidebarView : Canvas
{
    readonly Body body = new();
    readonly Canvas contents = new(); // cut off at the body's outline
    readonly Tap gear;
    readonly ScaleTransform gearScale = new();
    readonly TranslateTransform gearMove = new();
    readonly RotateTransform gearTurn = new();

    public readonly StripIcon[] Icons =
    [
        new("Music", null, default), new("Claude usage", "claude", Ui.ClaudeOrange), new("Codex usage", "codex", Ui.CodexLavender),
        new("System", "pc", Ui.SystemGreen), new("Shelf", "shelf", Ui.ShelfGray, disc: true), new("Timer", "timer", Ui.TimerBlue),
    ];
    public readonly MusicPanel Music;
    public readonly UsagePanel Claude = new("Claude"), Codex = new("Codex");
    public readonly SystemPanel Load = new();
    public readonly ShelfPanel Shelf = new();
    public readonly TimerPanel Timer;
    public readonly SettingsPanel Settings = new();
    public readonly PocketPanel Pocket = new();
    public readonly Panel[] Panels; // in the same order as the icons
    public event Action? GearClicked;
    /// <summary>What's behind it is so dark that it needs a line around it.</summary>
    public bool OnDark;
    readonly SolidColorBrush rim = new(Colors.White) { Opacity = 0 };
    readonly Pen line;

    public SidebarView(Player player, Countdown timer)
    {
        (Music, Timer) = (new(player), new(timer));
        Panels = [Music, Claude, Codex, Load, Shelf, Timer];
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Grayscale);
        TextOptions.SetTextHintingMode(this, TextHintingMode.Animated); // no snapping to whole pixels while it moves

        line = new(rim, 1);
        var icon = new Icon("gear", 23) { RenderTransformOrigin = new(0.5, 0.5), RenderTransform = gearTurn, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var disc = new Ellipse { Fill = Brushes.Black, Stroke = rim, StrokeThickness = 1, Margin = new(-0.5) }; // the line is centered on the edge, like the body's
        gear = new Tap(new Grid { Width = 50, Height = 50, Children = { disc, icon } }, pressed: 1)
        {
            Width = 50, Height = 50, CornerRadius = new(25), RenderTransformOrigin = new(0.5, 0.5), Visibility = Visibility.Hidden,
            RenderTransform = new TransformGroup { Children = { gearScale, gearMove } },
        }.Named("Settings");
        gear.MouseEnter += (_, _) => Ui.Animate(gearTurn, RotateTransform.AngleProperty, 60, 0.5, Ui.Pop);
        gear.MouseLeave += (_, _) => Ui.Animate(gearTurn, RotateTransform.AngleProperty, 0, 0.5, Ui.Pop);
        gear.Click += () => GearClicked?.Invoke();

        Children.Add(body); Children.Add(contents); Children.Add(gear);
        foreach (var p in Panels) contents.Children.Add(p);
        foreach (var i in Icons) contents.Children.Add(i);
        contents.Children.Add(Pocket); contents.Children.Add(Settings);
    }

    /// <returns>Something is still fading.</returns>
    public bool Draw(Motion m, Side side, double seconds)
    {
        const double width = Motion.Reach;
        bool right = side == Side.Right, fading = false;
        const double full = 0.28;
        rim.Opacity = Math.Clamp(rim.Opacity + (OnDark ? seconds : -seconds) / 0.3 * full, 0, full);
        fading |= rim.Opacity != (OnDark ? full : 0);
        contents.Clip = body.Draw(m, u => right ? width - u : u, rim.Opacity > 0 ? line : null);

        double edge = m.ContentEdge;
        Music.Grow(Math.Clamp(Math.Min(m.Grow.X, (m.BubbleBottom.X - m.BubbleTop.X - 94) / 308), 0, 1)); // so the cover can't outgrow the bubble
        void Show(Panel p, bool on, double under = 0, double? w = null) =>
            fading |= p.Show(on, right ? width - edge : edge - (w ?? p.Box.W), m.BubbleTop.X, under, seconds);
        for (int i = 0; i < Panels.Length; i++)
        {
            double w = Panels[i].Box.W;
            if (Panels[i] == Shelf) w = Shelf.Width = Shelf.On ? Math.Clamp(edge - m.Inset.X, 1, w) : w; // it changes size with its files, so while it's open it takes the room there is so far
            Show(Panels[i], m.Active == i && m.BubbleW.X - m.Inset.X > w * 0.8, m.Inset.X - (edge - w), w);
            Icons[i].Place(m.Items[i], right ? width - Motion.Strip : 0);
        }
        Show(Pocket, m.Pocket && m.BubbleW.X > Pocket.Box.W * 0.6);
        Show(Settings, m.Settings && !m.Hidden && m.BubbleW.X > Settings.Box.W * 0.7);

        double scale = Math.Max(0, m.GearCurve.X);
        gear.Visibility = scale < 0.02 ? Visibility.Hidden : Visibility.Visible;
        gearScale.ScaleX = gearScale.ScaleY = scale;
        (gearMove.X, gearMove.Y) = ((right ? width - Motion.GearU : Motion.GearU) - 25, m.GearY - 25);
        return fading;
    }

    sealed class Body : FrameworkElement
    {
        static readonly Brush Green = Ui.Solid(Ui.Green), Amber = Ui.Solid(Ui.Amber), Orange = Ui.Solid(Ui.ClaudeOrange), Red = Ui.Solid(Ui.Red), Blue = Ui.Solid(Ui.TimerBlue);
        static Brush PillColor(Alert alert) => alert switch { Alert.Done => Green, Alert.Ask => Amber, Alert.High => Orange, Alert.Out => Red, _ => Blue };

        readonly DrawingVisual visual = new();
        public Body() => AddVisualChild(visual);
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => visual;

        public Geometry Draw(Motion m, Func<double, double> toX, Pen? line)
        {
            var shape = new StreamGeometry();
            using (var context = shape.Open()) m.Outline(toX, new PathWriter(context));
            shape.Freeze();
            using var dc = visual.RenderOpen();
            dc.DrawGeometry(Brushes.Black, line, shape);
            var p = m.Pill();
            if (p.TrackOpacity <= 0) return shape;
            double x = toX(p.U) - p.Thick / 2, r = p.Thick / 2;
            dc.PushOpacity(p.TrackOpacity);
            dc.DrawRoundedRectangle(Ui.PillTrack, null, new(x, p.Top, p.Thick, p.Length), r, r);
            dc.Pop();
            dc.PushOpacity(p.DrainOpacity);
            dc.DrawRoundedRectangle(PillColor(p.Alert), null, new(x, p.DrainTop, p.Thick, p.DrainLength), r, r);
            dc.Pop();
            return shape;
        }
    }

    readonly struct PathWriter(StreamGeometryContext c) : IPath
    {
        public void Move(double x, double y) => c.BeginFigure(new(x, y), true, false);
        public void Line(double x, double y) => c.LineTo(new(x, y), true, false);
        public void Curve(double x1, double y1, double x2, double y2, double x, double y) => c.BezierTo(new(x1, y1), new(x2, y2), new(x, y), true, true);
        public void Close() { }
    }
}
