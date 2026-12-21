using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace SmartSidebar;

/// <summary>Colors, font and animation helpers, all from mockup.css.</summary>
static class Ui
{
    public static readonly FontFamily Font = new(new Uri("pack://application:,,,/SmartSidebar;component/"), "./Fonts/#Inter, Segoe UI");
    public static readonly FontWeight Medium = FontWeights.Medium, Regular = FontWeights.Normal;

    public static readonly Brush Ink = Solid(0xf4f5f7), Dim = Solid(0x9a9da3), Faint = Solid(0x6a6f78), Track = Solid(0x323335), PillTrack = Solid(0x37383b),
        Disc = Solid(0x1e1f21), Well = Solid(0x17181b);
    public static readonly Color ClaudeOrange = Rgb(0xd97757), CodexLavender = Rgb(0xa67be2), SystemGreen = Rgb(0x4dfab4), TimerBlue = Rgb(0x4a9eff), ShelfGray = Rgb(0xc3cad6),
        Green = Rgb(0x3ddc84), Amber = Rgb(0xffb020), Red = Rgb(0xff4b4b), Chosen = Rgb(0x34373d);

    public static Color Rgb(int hex) => Color.FromRgb((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
    public static Brush Solid(int hex) => Solid(Rgb(hex));
    public static Brush Solid(Color color) { var b = new SolidColorBrush(color); b.Freeze(); return b; }

    public static TextBlock Text(double size, double line, FontWeight weight, Brush brush, string text = "") => new()
    {
        Text = text, FontFamily = Font, FontSize = size, FontWeight = weight, Foreground = brush,
        LineHeight = line, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, TextTrimming = TextTrimming.CharacterEllipsis,
    };

    /// <summary>Digits that are all equally wide.</summary>
    public static TextBlock Tabular(this TextBlock text) { text.Typography.NumeralAlignment = FontNumeralAlignment.Tabular; return text; }

    public static double Width(string text, double size, FontWeight weight)
    {
        var t = Text(size, size * 1.3, weight, Ink, text);
        t.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(t.DesiredSize.Width);
    }

    public static T At<T>(this T e, double x, double y) where T : UIElement { Canvas.SetLeft(e, x); Canvas.SetTop(e, y); return e; }
    public static T Named<T>(this T e, string name) where T : UIElement { AutomationProperties.SetName(e, name); return e; }
    public static T Size<T>(this T e, double w, double h) where T : FrameworkElement { (e.Width, e.Height) = (w, h); return e; }

    // The mockup's curves: pop overshoots a little
    public static readonly KeySpline Pop = new(0.2, 1.25, 0.35, 1), Glide = new(0.2, 0.9, 0.3, 1), Ease = new(0.25, 0.1, 0.25, 1);

    public static void Animate(IAnimatable on, DependencyProperty property, double to, double seconds, KeySpline curve, double delay = 0) =>
        on.BeginAnimation(property, new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromSeconds(delay), KeyFrames = { new SplineDoubleKeyFrame(to, TimeSpan.FromSeconds(seconds), curve) } });

    public static void Scale(ScaleTransform on, double to, double seconds, KeySpline curve)
    {
        Animate(on, ScaleTransform.ScaleXProperty, to, seconds, curve);
        Animate(on, ScaleTransform.ScaleYProperty, to, seconds, curve);
    }

    public static void Animate(SolidColorBrush brush, Color to, double seconds) =>
        brush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(to, TimeSpan.FromSeconds(seconds)));

    public static string Clock(double seconds) => string.Create(CultureInfo.InvariantCulture, $"{(int)(seconds / 60)}:{(int)(seconds % 60):00}");
}

/// <summary>One of the mockup's 24x24 icons.</summary>
sealed class Icon : FrameworkElement
{
    const string Claude = "m4.7144 15.9555 4.7174-2.6471.079-.2307-.079-.1275h-.2307l-.7893-.0486-2.6956-.0729-2.3375-.0971-2.2646-.1214-.5707-.1215-.5343-.7042.0546-.3522.4797-.3218.686.0608 1.5179.1032 2.2767.1578 1.6514.0972 2.4468.255h.3886l.0546-.1579-.1336-.0971-.1032-.0972L6.973 9.8356l-2.55-1.6879-1.3356-.9714-.7225-.4918-.3643-.4614-.1578-1.0078.6557-.7225.8803.0607.2246.0607.8925.686 1.9064 1.4754 2.4893 1.8336.3643.3035.1457-.1032.0182-.0728-.164-.2733-1.3539-2.4467-1.445-2.4893-.6435-1.032-.17-.6194c-.0607-.255-.1032-.4674-.1032-.7285L6.287.1335 6.6997 0l.9957.1336.419.3642.6192 1.4147 1.0018 2.2282 1.5543 3.0296.4553.8985.2429.8318.091.255h.1579v-.1457l.1275-1.706.2368-2.0947.2307-2.6957.0789-.7589.3764-.9107.7468-.4918.5828.2793.4797.686-.0668.4433-.2853 1.8517-.5586 2.9021-.3643 1.9429h.2125l.2429-.2429.9835-1.3053 1.6514-2.0643.7286-.8196.85-.9046.5464-.4311h1.0321l.759 1.1293-.34 1.1657-1.0625 1.3478-.8804 1.1414-1.2628 1.7-.7893 1.36.0729.1093.1882-.0183 2.8535-.607 1.5421-.2794 1.8396-.3157.8318.3886.091.3946-.3278.8075-1.967.4857-2.3072.4614-3.4364.8136-.0425.0304.0486.0607 1.5482.1457.6618.0364h1.621l3.0175.2247.7892.522.4736.6376-.079.4857-1.2142.6193-1.6393-.3886-3.825-.9107-1.3113-.3279h-.1822v.1093l1.0929 1.0686 2.0035 1.8092 2.5075 2.3314.1275.5768-.3218.4554-.34-.0486-2.2039-1.6575-.85-.7468-1.9246-1.621h-.1275v.17l.4432.6496 2.3436 3.5214.1214 1.0807-.17.3521-.6071.2125-.6679-.1214-1.3721-1.9246L14.38 17.959l-1.1414-1.9428-.1397.079-.674 7.2552-.3156.3703-.7286.2793-.6071-.4614-.3218-.7468.3218-1.4753.3886-1.9246.3157-1.53.2853-1.9004.17-.6314-.0121-.0425-.1397.0182-1.4328 1.9672-2.1796 2.9446-1.7243 1.8456-.4128.164-.7164-.3704.0667-.6618.4008-.5889 2.386-3.0357 1.4389-1.882.929-1.0868-.0062-.1579h-.0546l-6.3385 4.1164-1.1293.1457-.4857-.4554.0608-.7467.2307-.2429 1.9064-1.3114Z";
    const string Codex = "M22.2819 9.8211a5.9847 5.9847 0 0 0-.5157-4.9108 6.0462 6.0462 0 0 0-6.5098-2.9A6.0651 6.0651 0 0 0 4.9807 4.1818a5.9847 5.9847 0 0 0-3.9977 2.9 6.0462 6.0462 0 0 0 .7427 7.0966 5.98 5.98 0 0 0 .511 4.9107 6.051 6.051 0 0 0 6.5146 2.9001A5.9847 5.9847 0 0 0 13.2599 24a6.0557 6.0557 0 0 0 5.7718-4.2058 5.9894 5.9894 0 0 0 3.9977-2.9001 6.0557 6.0557 0 0 0-.7475-7.0729zm-9.022 12.6081a4.4755 4.4755 0 0 1-2.8764-1.0408l.1419-.0804 4.7783-2.7582a.7948.7948 0 0 0 .3927-.6813v-6.7369l2.02 1.1686a.071.071 0 0 1 .038.052v5.5826a4.504 4.504 0 0 1-4.4945 4.4944zm-9.6607-4.1254a4.4708 4.4708 0 0 1-.5346-3.0137l.142.0852 4.783 2.7582a.7712.7712 0 0 0 .7806 0l5.8428-3.3685v2.3324a.0804.0804 0 0 1-.0332.0615L9.74 19.9502a4.4992 4.4992 0 0 1-6.1408-1.6464zM2.3408 7.8956a4.485 4.485 0 0 1 2.3655-1.9728V11.6a.7664.7664 0 0 0 .3879.6765l5.8144 3.3543-2.0201 1.1685a.0757.0757 0 0 1-.071 0l-4.8303-2.7865A4.504 4.504 0 0 1 2.3408 7.872zm16.5963 3.8558L13.1038 8.364 15.1192 7.2a.0757.0757 0 0 1 .071 0l4.8303 2.7913a4.4944 4.4944 0 0 1-.6765 8.1042v-5.6772a.79.79 0 0 0-.407-.667zm2.0107-3.0231l-.142-.0852-4.7735-2.7818a.7759.7759 0 0 0-.7854 0L9.409 9.2297V6.8974a.0662.0662 0 0 1 .0284-.0615l4.8303-2.7866a4.4992 4.4992 0 0 1 6.6802 4.66zM8.3065 12.863l-2.02-1.1638a.0804.0804 0 0 1-.038-.0567V6.0742a4.4992 4.4992 0 0 1 7.3757-3.4537l-.142.0805L8.704 5.459a.7948.7948 0 0 0-.3927.6813zm1.0976-2.3654l2.602-1.4998 2.6069 1.4998v2.9994l-2.5974 1.4997-2.6067-1.4997Z";

    static readonly Dictionary<string, (Geometry Shape, bool Filled)> All = new()
    {
        ["claude"] = Fill(Claude), ["codex"] = Fill(Codex),
        ["pc"] = Line("M8.5 6h7a2.5 2.5 0 0 1 2.5 2.5v7a2.5 2.5 0 0 1 -2.5 2.5h-7a2.5 2.5 0 0 1 -2.5 -2.5v-7a2.5 2.5 0 0 1 2.5 -2.5zM10 2.5V6M14 2.5V6M10 18v3.5M14 18v3.5M2.5 10H6M2.5 14H6M18 10h3.5M18 14h3.5"),
        ["shelf"] = Line("M4 13.5 6.6 5h10.8L20 13.5V19H4zM4 13.5h4.6l1.4 2.4h4l1.4-2.4H20"),
        ["timer"] = Line("M12 6a7.5 7.5 0 1 1 0 15a7.5 7.5 0 1 1 0 -15zM12 9.5v4l2.6 1.6M9.5 2.5h5"),
        ["music"] = Line("M9 18V5.5l10-2V16M6.5 15.5a2.5 2.5 0 1 1 0 5a2.5 2.5 0 1 1 0 -5zM16.5 13.5a2.5 2.5 0 1 1 0 5a2.5 2.5 0 1 1 0 -5z"),
        ["gear"] = Line("M12 9a3 3 0 1 1 0 6a3 3 0 1 1 0 -6z" + Gear()),
        ["plus"] = Line("M12 5v14M5 12h14"), ["minus"] = Line("M5 12h14"), ["x"] = Line("m5 5 14 14M19 5 5 19"), ["reset"] = Line("M5 12a7 7 0 1 0 2.2-5.1M5 4v4h4"),
        ["back"] = Line("M15 5l-7 7 7 7"), ["more"] = Line("m9.5 6 6 6-6 6"),
        ["prev"] = Fill("M6 5h2.5v14H6zM20 5v14L9.5 12z"), ["next"] = Fill("M15.5 5H18v14h-2.5zM4 5v14l10.5-7z"),
        ["play"] = Fill("M7 4.5v15L20 12z"), ["pause"] = Fill("M6.5 5h4v14h-4zM13.5 5h4v14h-4z"),
    };

    static (Geometry, bool) Line(string path) { var g = Geometry.Parse(path); g.Freeze(); return (g, false); }
    static (Geometry, bool) Fill(string path) { var g = Geometry.Parse("F1 " + path); g.Freeze(); return (g, true); }

    static string Gear()
    {
        var d = new System.Text.StringBuilder();
        for (int i = 0; i < 48; i++)
        {
            double a = i / 48.0 * 2 * Math.PI, r = 8.2 + 1.5 * Math.Tanh(2.2 * Math.Cos(a * 6));
            d.Append(CultureInfo.InvariantCulture, $"{(i > 0 ? 'L' : 'M')}{12 + r * Math.Sin(a):F3} {12 - r * Math.Cos(a):F3}");
        }
        return d.Append('Z').ToString();
    }

    readonly Brush brush;
    readonly double stroke;
    string name;

    public Icon(string name, double size, double stroke = 1.8, Brush? brush = null)
    {
        (this.name, this.stroke, this.brush) = (name, stroke, brush ?? Ui.Ink);
        Width = Height = size;
        IsHitTestVisible = false;
    }

    public string Shown { set { if (name != value) { name = value; InvalidateVisual(); } } }

    protected override void OnRender(DrawingContext dc)
    {
        var (shape, filled) = All[name];
        dc.PushTransform(new ScaleTransform(Width / 24, Width / 24));
        dc.DrawGeometry(filled ? brush : null, filled ? null : new Pen(brush, stroke) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }, shape);
        dc.Pop();
    }
}

/// <summary>A button: it shrinks while pressed and can light up under the mouse. It never takes focus.</summary>
class Tap : Border
{
    readonly Color normal, hover;
    readonly double pressed;
    readonly SolidColorBrush fill;
    readonly ScaleTransform scale = new();
    public event Action? Click;

    public Tap(UIElement? content = null, Color? normal = null, Color? hover = null, double pressed = 0.86)
    {
        this.normal = normal ?? Colors.Transparent;
        this.hover = hover ?? this.normal;
        this.pressed = pressed;
        Background = fill = new SolidColorBrush(this.normal);
        RenderTransform = scale;
        RenderTransformOrigin = new(0.5, 0.5);
        Cursor = Cursors.Hand;
        Child = content;
        if (content is FrameworkElement e) (e.HorizontalAlignment, e.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        MouseEnter += (_, _) => Ui.Animate(fill, this.hover, 0.15);
        MouseLeave += (_, _) => Ui.Animate(fill, this.normal, 0.15);
        MouseLeftButtonDown += (_, e) => { e.Handled = true; if (CaptureMouse()) Press(this.pressed); }; // only a capture is sure to end in LostMouseCapture
        MouseLeftButtonUp += (_, e) =>
        {
            if (!IsMouseCaptured) return;
            e.Handled = true;
            bool inside = new Rect(RenderSize).Contains(e.GetPosition(this));
            ReleaseMouseCapture();
            if (inside) Click?.Invoke();
        };
        LostMouseCapture += (_, _) => Press(1);
    }

    void Press(double to)
    {
        if (pressed == 1) return;
        Ui.Scale(scale, to, 0.3, Ui.Pop);
    }
}

/// <summary>The ring around a strip icon.</summary>
sealed class Ring : FrameworkElement
{
    static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(Ring), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly Pen Track = Frozen(new Pen(Ui.Track, 5.4));
    readonly Pen pen;
    double percent;

    public Ring(Color accent)
    {
        pen = Frozen(new Pen(Ui.Solid(accent), 4.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        Width = Height = 44;
    }

    static Pen Frozen(Pen pen) { pen.Freeze(); return pen; }

    public double Percent
    {
        set
        {
            value = Math.Clamp(value, 0, 100);
            if (value == percent) return;
            percent = value;
            Ui.Animate(this, ShownProperty, value, IsVisible ? 0.7 : 0, Ui.Glide); // animating out of sight would keep WPF busy for nothing
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        const double r = 19;
        var middle = new Point(22, 22);
        dc.DrawEllipse(null, Track, middle, r, r);
        double shown = Math.Clamp((double)GetValue(ShownProperty), 0, 100);
        if (shown < 0.05) return;
        if (shown > 99.9) { dc.DrawEllipse(null, pen, middle, r, r); return; }
        double a = shown / 100 * 2 * Math.PI;
        var arc = new StreamGeometry();
        using (var c = arc.Open())
        {
            c.BeginFigure(new(22, 22 - r), false, false);
            c.ArcTo(new(22 + r * Math.Sin(a), 22 - r * Math.Cos(a)), new(r, r), 0, shown > 50, SweepDirection.Clockwise, true, false);
        }
        arc.Freeze();
        dc.DrawGeometry(null, pen, arc);
    }
}

/// <summary>A number whose digits roll to their new value.</summary>
sealed class Rolling(double size) : StackPanel
{
    static readonly string Digits = string.Join('\n', Enumerable.Range(0, 10));
    readonly double line = size * 1.1, tighter = size * -0.035;
    string shape = "", shown = "";

    public void Show(string text)
    {
        if (text == shown) return;
        Orientation = Orientation.Horizontal;
        string now = new([.. text.Select(c => char.IsAsciiDigit(c) ? '0' : c)]);
        bool rebuild = now != shape;
        if (rebuild) { Children.Clear(); foreach (char c in text) Children.Add(Cell(c)); shape = now; }
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsAsciiDigit(text[i]) || !rebuild && text[i] == shown[i]) continue;
            var roll = (TranslateTransform)((Canvas)Children[i]).Children[0].RenderTransform;
            double to = -(text[i] - '0') * line;
            if (rebuild) roll.Y = to; else Ui.Animate(roll, TranslateTransform.YProperty, to, IsVisible ? 0.6 : 0, new(0.2, 0.9, 0.25, 1));
        }
        shown = text;
    }

    Canvas Cell(char c)
    {
        bool digit = char.IsAsciiDigit(c);
        var text = Ui.Text(size, line, Ui.Medium, Ui.Ink, digit ? Digits : c.ToString()).Tabular();
        text.TextTrimming = TextTrimming.None;
        text.RenderTransform = new TranslateTransform();
        text.Measure(new(double.PositiveInfinity, double.PositiveInfinity));
        return new Canvas { Width = text.DesiredSize.Width + tighter, Height = line, ClipToBounds = digit, Children = { text } };
    }
}

/// <summary>A progress bar.</summary>
sealed class Meter : FrameworkElement
{
    double part;
    Brush accent = Ui.Ink;
    public double Part { set { if (part != value) { part = Math.Clamp(value, 0, 1); InvalidateVisual(); } } }
    public Brush Accent { set { accent = value; InvalidateVisual(); } }

    protected override void OnRender(DrawingContext dc)
    {
        var all = new Rect(RenderSize);
        double r = all.Height / 2;
        dc.PushClip(new RectangleGeometry(all, r, r));
        dc.DrawRectangle(Ui.Track, null, all);
        if (part * all.Width > 0.1) dc.DrawRoundedRectangle(accent, null, new(0, 0, Math.Max(part * all.Width, all.Height), all.Height), r, r);
        dc.Pop();
    }
}

/// <summary>A picture with round corners. Drawn as a filled shape, so there is no clip whose corners could flash.</summary>
sealed class Picture : FrameworkElement
{
    Brush? brush;
    double radius;

    public Picture() => RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);

    public double Radius { set { if (radius != value) { radius = value; InvalidateVisual(); } } }
    public ImageSource? Image
    {
        set
        {
            brush = value == null ? Ui.Disc : new ImageBrush(value) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc) => dc.DrawRoundedRectangle(brush, null, new(RenderSize), radius, radius);
}
