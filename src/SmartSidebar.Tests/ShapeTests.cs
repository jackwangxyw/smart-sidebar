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
