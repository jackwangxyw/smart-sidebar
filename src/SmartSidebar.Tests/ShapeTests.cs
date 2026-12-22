using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SmartSidebar.Tests;

// shape.json holds what the mockup's shape.js draws for the same input.
public class ShapeTests
{
    record Rect(double A, double B, double W);
    record ShapeCase(string Name, Rect[] Rects, double Corner, double Notch, double Width, string D);
    record SpringCase(double K, double Z, double[] Xs);
    record Golden(ShapeCase[] Shapes, SpringCase[] Springs);

    static readonly Golden Data = JsonSerializer.Deserialize<Golden>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden", "shape.json")), JsonSerializerOptions.Web)!;

    class Recorder : IPath
    {
        public readonly StringBuilder D = new();
        static string P(double x, double y) => string.Create(CultureInfo.InvariantCulture, $"{x:F6} {y:F6}");
        public void Move(double x, double y) => D.Append('M').Append(P(x, y));
        public void Line(double x, double y) => D.Append('L').Append(P(x, y));
        public void Curve(double x1, double y1, double x2, double y2, double x, double y) =>
            D.Append('C').Append(P(x1, y1)).Append(' ').Append(P(x2, y2)).Append(' ').Append(P(x, y));
        public void Close() => D.Append('Z');
    }

    public static TheoryData<int> ShapeCases => [.. Enumerable.Range(0, Data.Shapes.Length)];

    [Theory, MemberData(nameof(ShapeCases))]
    public void Outline_matches_the_mockup(int i)
    {
        var c = Data.Shapes[i];
        var path = new Recorder();
        Shape.Outline(Shape.Profile([.. c.Rects.Select(r => new Span(r.A, r.B, r.W))]), c.Corner, c.Notch, u => c.Width - u, path);
        AssertSamePath(c.D, path.D.ToString(), c.Name);
    }

    // The outline as short straight pieces.
    class Points : IPath
    {
        public readonly List<(double X, double Y)> All = [];
        public void Move(double x, double y) => All.Add((x, y));
        public void Line(double x, double y) { var (a, b) = All[^1]; for (int i = 1; i <= 3; i++) All.Add((a + (x - a) * i / 3, b + (y - b) * i / 3)); }
        public void Curve(double x1, double y1, double x2, double y2, double x, double y)
        {
            var (a, b) = All[^1];
            for (int i = 1; i <= 10; i++)
            {
                double t = i / 10.0, u = 1 - t;
                All.Add((u * u * u * a + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x, u * u * u * b + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t * t * t * y));
            }
        }
        public void Close() { }
        public double Farthest(Points from) => All.Max(p => Enumerable.Range(1, from.All.Count - 1).Min(i => Away(p, from.All[i - 1], from.All[i])));
        public static double Away((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
        {
            double x = b.X - a.X, y = b.Y - a.Y, all = x * x + y * y, t = all == 0 ? 0 : Math.Clamp(((p.X - a.X) * x + (p.Y - a.Y) * y) / all, 0, 1);
            return Math.Sqrt(Math.Pow(p.X - a.X - x * t, 2) + Math.Pow(p.Y - a.Y - y * t, 2));
        }
    }

    // The bar behind a bubble moves on its own spring, so its end slides past the bubble's. The round corner there used to collapse and pop back.
    [Theory]
    [InlineData(10.5, 276, true, false)] // the closed bar behind a pinned bubble
    [InlineData(10.5, 276, false, true)]
    [InlineData(10.5, 276, true, true)]
    [InlineData(68, 228, true, false)] // the open strip
    [InlineData(68, 228, false, true)]
    [InlineData(68, 110, true, true)] // a bubble on its way out
    public void The_corner_never_pops_when_the_bar_slides_past_the_bubble(double bar, double bubble, bool above, bool below)
    {
        NeverJumps(0, 80, past => Draw(36, new(300 - (above ? past : -50), 700 + (below ? past : -50), bar), new(300, 700, bubble)));
    }

    static Points Draw(double notch, params Span[] rects)
    {
        var path = new Points();
        Shape.Outline(Shape.Profile(rects), 36, notch, u => u, path);
        return path;
    }

    static void NeverJumps(double from, double to, Func<double, Points> draw)
    {
        var before = draw(from);
        for (double at = from + 0.25; at <= to; at += 0.25)
        {
            var now = draw(at);
            double moved = Math.Max(now.Farthest(before), before.Farthest(now));
            Assert.True(moved < 1.5, $"at {at} the outline jumped {moved:0.0} px");
            before = now;
        }
    }

    [Theory]
    [InlineData(10.5, 6)] [InlineData(10.5, 18)] [InlineData(10.5, 34)] [InlineData(10.5, 50)]
    [InlineData(68, 6)] [InlineData(68, 18)] [InlineData(68, 34)] [InlineData(68, 50)]
    public void The_end_never_jumps_when_the_bubble_grows_out_of_the_bar(double bar, double past)
    {
        NeverJumps(bar, bar + 80, bubble => Draw(36, new(300 - past, 700 + past, bar), new(300, 700, bubble)));
    }

    [Fact]
    public void A_bump_running_down_the_bar_never_makes_it_jump() =>
        NeverJumps(0, 100, percent => Draw(36, new(300, 460, 10.5), new(302 + 1.12 * percent, 346 + 1.12 * percent, 10.5 + 12 * Math.Sin(Math.PI * percent / 100))));

    // The gear sits in a quarter circle under the strip, 34 px around its middle.
    [Fact]
    public void The_gear_keeps_its_nest_while_a_bubble_slides_to_the_strips_end()
    {
        for (double past = 0; past <= 80; past += 0.5)
        {
            var path = Draw(34, new(300, 700 + past, 68), new(500, 700, 228));
            for (int degrees = 0; degrees <= 90; degrees += 5)
            {
                double a = degrees * Math.PI / 180, x = 34 - 34 * Math.Sin(a), y = 700 + past + 34 - 34 * Math.Cos(a);
                double off = Enumerable.Range(1, path.All.Count - 1).Min(i => Points.Away((x, y), path.All[i - 1], path.All[i]));
                Assert.True(off < 0.3, $"{past} px of strip under the bubble: the nest is {off:0.0} px off");
            }
        }
    }

    [Fact]
    public void Spring_matches_the_mockup()
    {
        foreach (var c in Data.Springs)
        {
            var s = new Spring(10) { Target = 250, V = -40 };
            for (int i = 0; i < c.Xs.Length; i++)
            {
                if (i == 120) s.Target = 60;
                s.Step(1.0 / 300, c.K, c.Z);
                Assert.Equal(c.Xs[i], s.X, 1e-6);
            }
        }
    }

    [Fact]
    public void Spring_snap_stops_it_dead()
    {
        var s = new Spring(0) { Target = 100 };
        s.Step(0.01, 340, 0.8);
        s.Snap(30);
        s.Step(0.01, 340, 0.8);
        Assert.Equal((30.0, 30.0, 0.0), (s.X, s.Target, s.V));
    }

    static void AssertSamePath(string want, string got, string name)
    {
        static string Commands(string d) => Regex.Replace(d, "[^A-Z]", "");
        static double[] Numbers(string d) => [.. Regex.Matches(d, @"-?\d+(\.\d+)?").Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture))];
        Assert.True(Commands(want) == Commands(got), $"{name}: commands {Commands(want)} became {Commands(got)}");
        double[] w = Numbers(want), g = Numbers(got);
        Assert.Equal(w.Length, g.Length);
        for (int i = 0; i < w.Length; i++) // the mockup rounds to 2 decimals
            Assert.True(Math.Abs(w[i] - g[i]) < 0.0051, $"{name}: number {i} should be {w[i]}, is {g[i]}");
    }
}
