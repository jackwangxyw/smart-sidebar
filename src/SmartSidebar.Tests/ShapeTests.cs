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
        Shape.Outline(Shape.Profile([.. c.Rects.Select(r => new Span(r.A, r.B, r.W))]), c.Corner, c.Corner, c.Notch, u => c.Width - u, path);
        AssertSamePath(c.D, path.D.ToString(), c.Name);
    }

    // The outline as short straight pieces.
    class Points : IPath
    {
        public readonly List<(double X, double Y)> All = [];
        public void Move(double x, double y) => All.Add((x, y));
        public void Line(double x, double y) { var (a, b) = All[^1]; for (int i = 1; i <= 8; i++) All.Add((a + (x - a) * i / 8, b + (y - b) * i / 8)); }
        public void Curve(double x1, double y1, double x2, double y2, double x, double y)
        {
            var (a, b) = All[^1];
            for (int i = 1; i <= 24; i++)
            {
                double t = i / 24.0, u = 1 - t;
                All.Add((u * u * u * a + 3 * u * u * t * x1 + 3 * u * t * t * x2 + t * t * t * x, u * u * u * b + 3 * u * u * t * y1 + 3 * u * t * t * y2 + t * t * t * y));
            }
        }
        public void Close() { }
        public double Farthest(Points from) => All.Max(p => Enumerable.Range(1, from.All.Count - 1).Min(i => Away(p, from.All[i - 1], from.All[i])));
        static double Away((double X, double Y) p, (double X, double Y) a, (double X, double Y) b)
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
        Points At(double past)
        {
            var path = new Points();
            Shape.Outline(Shape.Profile([new(300 - (above ? past : -50), 700 + (below ? past : -50), bar), new(300, 700, bubble)]), 36, 36, 36, u => u, path);
            return path;
        }
        var before = At(0);
        for (double past = 0.25; past <= 80; past += 0.25)
        {
            var now = At(past);
            double moved = Math.Max(now.Farthest(before), before.Farthest(now));
            Assert.True(moved < 1.5, $"{past} px past the bubble the outline jumped {moved:0.0} px");
            before = now;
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
