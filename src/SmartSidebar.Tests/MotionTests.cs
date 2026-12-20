using System.IO;
using System.Text.Json;

namespace SmartSidebar.Tests;

// motion.json holds what the mockup did, frame by frame, for the same mouse path.
public class MotionTests
{
    record Trace(string Name, double Up, double Height, double Fps, int HideAt, double[][] Sizes, double[][] Mouse, double[][] Frames);

    static readonly Trace[] Traces = JsonSerializer.Deserialize<Trace[]>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "golden", "motion.json")), JsonSerializerOptions.Web)!;

    public static TheoryData<string> Names => [.. Traces.Select(t => t.Name)];

    static Motion Start(double height = 1440, double up = 0.5) =>
        new([new(219, 94), new(160, 94), new(160, 94), new(232, 94), new(296, 126), new(262, 94)], height, up);

    [Theory, MemberData(nameof(Names))]
    public void Moves_like_the_mockup(string name)
    {
        var t = Traces.Single(x => x.Name == name);
        var m = new Motion([.. t.Sizes.Select(s => new ItemSize(s[0], s[1]))], t.Height, t.Up);
        string[] what = ["strip width", "strip top", "strip bottom", "bubble width", "bubble top", "bubble bottom", "gear curve",
            "first icon y", "last icon y", "icon fade", "icon size", "open", "hovered"];
        var bounds = new Bounds();
        for (int i = 0; i < t.Frames.Length; i++)
        {
            m.Mouse = t.Mouse[i][0] == 1 ? new(t.Mouse[i][1], t.Mouse[i][2]) : null;
            if (i + 1 == t.HideAt) m.Hidden = true;
            m.Frame(1 / t.Fps);
            if (m.Hidden && m.OffScreen) m.Hidden = false;
            m.Outline(u => u, bounds);
            Assert.True(bounds.Top >= m.Extent.Top && bounds.Bottom <= m.Extent.Bottom && bounds.Reach <= Motion.Reach,
                $"frame {i}: the body spans {bounds.Top}..{bounds.Bottom} reaching {bounds.Reach}, the window {m.Extent} reaching {Motion.Reach}");
            double[] got = [m.StripW.X, m.Top.X, m.Bottom.X, m.BubbleW.X, m.BubbleTop.X, m.BubbleBottom.X, m.GearCurve.X,
                m.Items[0].Y.X, m.Items[^1].Y.X, m.Items[3].Show.X, m.Items[3].Size.X, m.Open ? 1 : 0, m.Hover ?? -1];
            for (int k = 0; k < got.Length; k++)
                Assert.True(Math.Abs(got[k] - t.Frames[i][k]) < 1e-4, $"frame {i}: {what[k]} should be {t.Frames[i][k]}, is {got[k]}");
        }
    }

    class Bounds : IPath
    {
        public double Top = double.MaxValue, Bottom = double.MinValue, Reach;
        void Add(double u, double v) { Top = Math.Min(Top, v); Bottom = Math.Max(Bottom, v); Reach = Math.Max(Reach, u); }
        public void Move(double x, double y) => Add(x, y);
        public void Line(double x, double y) => Add(x, y);
        public void Curve(double x1, double y1, double x2, double y2, double x, double y) { Add(x1, y1); Add(x2, y2); Add(x, y); }
        public void Close() { }
    }

    static void Run(Motion m, double seconds, MousePoint? mouse)
    {
        m.Mouse = mouse;
        for (int i = 0; i < seconds * 300; i++) m.Frame(1.0 / 300);
    }

    [Fact]
    public void Is_settled_when_idle_from_the_start()
    {
        var m = Start();
        Assert.True(m.Settled);
        m.Frame(1.0 / 300);
        Assert.True(m.Settled);
        Assert.False(m.Open);
    }

    [Fact]
    public void Is_not_settled_while_a_delay_runs()
    {
        var m = Start();
        Run(m, 0.02, new(1, 720)); // on the bar, 40 ms not up yet
        Assert.False(m.Open);
        Assert.False(m.Settled);
        Run(m, 0.1, new(1, 720));
        Run(m, 3, new(34, 720));
        Assert.True(m.Open);
        Assert.True(m.Settled);
        Run(m, 0.1, new(900, 720)); // gone, 220 ms not up yet
        Assert.True(m.Open);
        Assert.False(m.Settled);
    }

    [Fact]
    public void Closes_and_settles_back_to_exactly_the_idle_bar()
    {
        var m = Start();
        Run(m, 2, new(1, 720));
        Assert.True(m.Open);
        Run(m, 4, null);
        Assert.False(m.Open);
        Assert.True(m.Settled);
        Assert.Equal((6.0, 655.0, 785.0), (m.StripW.X, m.Top.X, m.Bottom.X), Near);
    }

    [Fact]
    public void Mouse_resting_anywhere_in_the_open_sidebar_keeps_it_open()
    {
        foreach (var p in new MousePoint[] { new(0, 720), new(60, 500), new(67, 940) })
        {
            var m = Start();
            Run(m, 0.5, new(1, 720));
            Run(m, 5, p);
            Assert.True(m.Open, p.ToString());
        }
    }

    [Fact]
    public void A_long_stall_moves_at_most_50_ms()
    {
        Motion a = Start(), b = Start();
        Run(a, 0.2, new(1, 720)); Run(b, 0.2, new(1, 720));
        a.Frame(10); b.Frame(0.05);
        Assert.Equal(b.StripW.X, a.StripW.X, 1e-9);
    }

    [Fact]
    public void Works_with_one_item_and_with_none()
    {
        foreach (ItemSize[] items in new ItemSize[][] { [new(160, 94)], [] })
        {
            var m = new Motion(items, 1440, 0.5);
            Run(m, 2, new(1, 720));
            Assert.True(m.Open);
            Assert.Equal(items.Length == 0 ? null : 0, m.Hover);
            Run(m, 4, null);
            Assert.False(m.Open);
            Assert.True(m.Settled);
        }
    }

    [Fact]
    public void Hiding_closes_it_and_the_mouse_cant_bring_it_back()
    {
        var m = Start();
        Run(m, 1, new(1, 720));
        Assert.True(m.Open);
        m.Hidden = true;
        Assert.False(m.Settled);
        Run(m, 3, new(0, 720));
        Assert.False(m.Open);
        Assert.True(m.OffScreen);
        Assert.True(m.Settled);
        var bounds = new Bounds();
        m.Outline(u => u, bounds);
        Assert.Equal(0, bounds.Reach); // nothing left to draw
        m.Hidden = false;
        Run(m, 0.5, new(0, 720));
        Assert.True(m.Open);
    }

    [Fact]
    public void Can_start_off_screen_and_slide_in()
    {
        var m = Start();
        m.StartOffScreen();
        Assert.False(m.Settled);
        Assert.Equal((0.0, 655.0, 785.0), (m.StripW.X, m.Top.X, m.Bottom.X));
        Run(m, 3, null);
        Assert.True(m.Settled);
        Assert.Equal(6, m.StripW.X, 0.02);
    }

    [Fact]
    public void Window_is_only_as_tall_as_it_needs_and_never_leaves_the_screen()
    {
        Assert.True(Start().Extent.Bottom - Start().Extent.Top < 760);
        foreach (double height in new double[] { 600, 1080, 1440, 1600 })
            foreach (double up in new[] { 0.08, 0.25, 0.5, 0.75, 0.92 })
            {
                var e = Start(height, up).Extent;
                Assert.True(e.Top >= 0 && e.Bottom <= height && e.Bottom > e.Top, $"{height} {up}: {e}");
            }
    }

    static readonly IEqualityComparer<(double, double, double)> Near = EqualityComparer<(double, double, double)>.Create(
        (a, b) => Math.Abs(a.Item1 - b.Item1) < 0.02 && Math.Abs(a.Item2 - b.Item2) < 0.02 && Math.Abs(a.Item3 - b.Item3) < 0.02, _ => 0);
}
