using System.IO;
using System.Text.Json;

namespace SmartSidebar.Tests;

// motion.json holds what the mockup did, frame by frame, for the same mouse path.
public class MotionTests
{
    record Act(int I, string What, string Arg);
    record Trace(string Name, double Up, double Height, double Fps, int HideAt, Act[] Acts, double[][] Sizes, double[][] Mouse, double[][] Frames);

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
            "first icon y", "last icon y", "icon fade", "icon size", "open", "active item", "inset", "big music", "corner radius", "hop", "settings fade", "gear y",
            "pocket", "settings", "left side", "pill track", "pill fill", "pill u", "pill thickness", "pill top", "pill length", "fill top", "fill length", "rect count",
            .. Enumerable.Range(0, 9).Select(k => $"rect {k / 3} {"abw"[k % 3]}")];
        var bounds = new Bounds();
        m.RingSeconds = 1.99;
        bool left = false, flip = false; double timer = 600;
        for (int i = 0; i < t.Frames.Length; i++)
        {
            m.Mouse = t.Mouse[i][0] == 1 ? new(t.Mouse[i][1], t.Mouse[i][2]) : null;
            foreach (var act in t.Acts.Where(a => a.I == i + 1))
                switch (act.What)
                {
                    case "pin": m.Click(int.Parse(act.Arg)); break;
                    case "run": m.Items[int.Parse(act.Arg)].Available ^= true; break;
                    case "big": m.BigMusic = !m.BigMusic; m.Items[0].Bubble = m.BigMusic ? new(276, 402) : new(219, 94); break;
                    case "settings": m.Settings = !m.Settings; break;
                    case "flip": m.Hidden = flip = true; break;
                    case "signal": if (act.Arg == "timer") m.Ring(); else m.Raise(Enum.Parse<Alert>(act.Arg, true)); break;
                    case "seen": m.ClearMessage(); m.ClearUsage(); break;
                    case "timer": m.TimerRunning = act.Arg == "1"; timer = 600; break;
                    case "carry": m.Carrying = act.Arg == "1"; break;
                    case "drop": m.Drop(); break;
                    case "gulp": m.Gulp(); break;
                    default: throw new InvalidOperationException(act.What);
                }
            if (i + 1 == t.HideAt) m.Hidden = true;
            m.Frame(1 / t.Fps);
            if (m.Hidden && m.OffScreen) { m.Hidden = false; left ^= flip; }
            if (m.TimerRunning) timer -= 1 / t.Fps;
            m.TimerLeft = timer / 600;
            var pill = m.Pill();
            var body = m.Body();
            double[] got = [m.StripW.X, m.Top.X, m.Bottom.X, m.BubbleW.X, m.BubbleTop.X, m.BubbleBottom.X, m.GearCurve.X,
                m.Items[0].Y.X, m.Items[^1].Y.X, m.Items[3].Show.X, m.Items[3].Size.X, m.Open ? 1 : 0, m.Active ?? -1,
                m.Inset.X, m.Grow.X, m.Round.X, m.HopHeight, m.SettingsFade.X, m.GearY, m.Pocket ? 1 : 0, m.Settings ? 1 : 0, left ? 1 : 0,
                pill.TrackOpacity, pill.DrainOpacity, pill.U, pill.Thick, pill.Top, pill.Length, pill.DrainTop, pill.DrainLength,
                body.Count, .. body.SelectMany(r => new[] { r.A, r.B, r.W })];
            for (int k = 0; k < got.Length; k++)
                Assert.True(Math.Abs(got[k] - t.Frames[i][k]) < 2e-4, $"frame {i}: {what[k]} should be {t.Frames[i][k]}, is {got[k]}");
            m.Outline(u => u, bounds);
            Assert.True(bounds.Top >= 0 && bounds.Bottom <= t.Height && bounds.Reach <= Motion.Reach,
                $"frame {i}: the body spans {bounds.Top}..{bounds.Bottom} reaching {bounds.Reach}, the window {t.Height} reaching {Motion.Reach}");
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

    [Theory, InlineData(4, 80), InlineData(12, 260), InlineData(6, 130)]
    public void Closed_bar_and_where_it_can_be_hovered_follow_its_size(double width, double length)
    {
        var m = Start();
        m.BarWidth = width; m.BarLength = length;
        m.Fit(1440, 0.5);
        Run(m, 3, null);
        Assert.True(m.Settled);
        Assert.Equal((width, 720 - length / 2, 720 + length / 2), (m.StripW.X, m.Top.X, m.Bottom.X), Near);
        Assert.Equal((720 - length / 2, 720 + length / 2), m.Bar);

        Run(m, 1, new(width + 10, 720)); // a little past the bar's edge
        Assert.False(m.Open);
        Run(m, 1, new(1, 720 - length / 2 + 2)); // just inside its end
        Assert.True(m.Open);
    }

    [Fact]
    public void Settings_stay_put_while_a_slider_is_held_and_move_when_let_go()
    {
        var m = Start();
        m.Settings = true;
        Run(m, 2, new(30, 720));
        double top = m.BubbleTop.X;
        m.HoldSettings = true;
        m.Fit(1440, 0.25); // dragging Height down moves the strip
        Run(m, 2, new(30, 720));
        Assert.Equal(top, m.BubbleTop.X, 0.01);
        m.HoldSettings = false;
        m.Fit(1440, 0.25);
        Run(m, 2, new(30, 720));
        Assert.True(m.BubbleTop.X > top + 100, $"{top} -> {m.BubbleTop.X}");
    }

    [Fact]
    public void Resizing_the_bar_while_closed_springs_to_the_new_size()
    {
        var m = Start();
        Run(m, 3, null);
        m.BarWidth = 10; m.BarLength = 200;
        m.Fit(1440, 0.5);
        Assert.False(m.Settled);
        Run(m, 3, null);
        Assert.Equal((10.0, 620.0, 820.0), (m.StripW.X, m.Top.X, m.Bottom.X), Near);
    }

    [Fact]
    public void Can_start_off_screen_and_slide_in()
    {
        var m = Start();
        m.Enter(1440, 0.5);
        Assert.False(m.Settled);
        Assert.Equal((0.0, 655.0, 785.0), (m.StripW.X, m.Top.X, m.Bottom.X));
        Run(m, 3, null);
        Assert.True(m.Settled);
        Assert.Equal(6, m.StripW.X, 0.02);
    }

    // The mockup lets a new alert replace the old one. The app doesn't: the timer goes first, then the Claude alert comes back.
    [Theory, InlineData(true), InlineData(false)]
    public void Ringing_timer_goes_first_and_the_Claude_alert_comes_back(bool claudeFirst)
    {
        var m = Start();
        if (claudeFirst) { m.Raise(Alert.Done); Run(m, 1, null); m.Ring(); } else { m.Ring(); Run(m, 1, null); m.Raise(Alert.Done); }
        Run(m, 1, null);
        Assert.Equal(Alert.Timer, m.Showing);
        double waited = 0;
        for (; m.Showing == Alert.Timer && waited < 20; waited += 0.01) Run(m, 0.01, null);
        Assert.InRange(waited, 13, 17);
        Assert.Equal(Alert.Done, m.Showing);
        Assert.True(m.Pill().DrainLength < m.Pill().Length); // and starts its fill over, since nobody saw it
        Assert.Equal(m.Pill().Top, m.Pill().DrainTop);
    }

    [Fact]
    public void Hovering_stops_the_timer_but_keeps_the_Claude_alert_for_later()
    {
        var m = Start();
        m.Raise(Alert.Ask); m.Ring();
        Run(m, 1, null);
        Run(m, 1, new(1, 720));
        Assert.Equal((true, 5, Alert.Ask), (m.Open, m.Hover, m.Showing));
        Run(m, 1, null);
        Run(m, 1, new(1, 720));
        Assert.Equal((true, 1, Alert.None), (m.Open, m.Hover, m.Showing));
    }

    [Fact]
    public void Going_to_Claude_clears_its_alert_but_not_the_timer()
    {
        var m = Start();
        m.Raise(Alert.Ask); m.Ring(); m.ClearMessage();
        Run(m, 1, null);
        Assert.Equal(Alert.Timer, m.Showing);
        Run(m, 16, null);
        Assert.Equal(Alert.None, m.Showing);
        m.Raise(Alert.Done); m.ClearUsage();
        Assert.Equal(Alert.Done, m.Showing); // a limit reset only clears the limit warnings
        m.Raise(Alert.High); m.ClearUsage();
        Assert.Equal(Alert.Done, m.Showing); // nobody saw it yet
    }

    [Fact]
    public void Items_follow_the_order_and_slide_when_it_changes()
    {
        var m = Start();
        double[] places = [.. m.Items.Select(i => i.Y.X)];
        Run(m, 1, new(1, 720));
        m.Order = [5, 0, 1, 2, 3, 4];
        m.Frame(0.004);
        Assert.Equal(places[0], m.Items[5].Y.Target);
        Assert.Equal(places[1], m.Items[0].Y.Target);
        Assert.InRange(m.Items[5].Y.X, places[0] + 1, places[5]); // on its way
        Run(m, 3, new(30, places[0]));
        Assert.Equal(5, m.Hover);
    }

    [Fact]
    public void Moves_to_another_height_and_screen_and_keeps_its_state()
    {
        var m = Start();
        m.Click(3); m.Settings = true; m.BigMusic = true; m.Raise(Alert.Ask); m.TimerRunning = true;
        Run(m, 2, null);
        m.Fit(1080, 0.25);
        Run(m, 2, null);
        var b = new Bounds(); m.Outline(u => u, b);
        Assert.InRange((b.Top + b.Bottom) / 2, 600, 900);
        m.Hidden = true; Run(m, 2, null);
        m.Enter(1600, 0.5);
        Assert.Equal((0.0, 0.0), (m.StripW.X, m.BubbleW.X));
        Run(m, 2, null);
        b = new(); m.Outline(u => u, b);
        Assert.InRange((b.Top + b.Bottom) / 2, 780, 820);
        Assert.Equal((true, 3, true, Alert.Ask, true), (m.Settings, m.Pinned, m.BigMusic, m.Showing, m.TimerRunning));
        m.Settings = false; Run(m, 2, null);
        Assert.Equal(3, m.Active);
    }

    [Fact]
    public void Ring_time_zero_rings_until_hovered()
    {
        var m = Start();
        m.RingSeconds = 0; m.Ring();
        Run(m, 300, null);
        Assert.Equal(Alert.Timer, m.Showing);
        Run(m, 1, new(1, 720));
        Assert.Equal(Alert.None, m.Showing);
    }

    [Theory, InlineData(0.0), InlineData(15.0)]
    public void Nothing_hops_over_a_fullscreen_app(double ringSeconds)
    {
        var m = Start();
        m.RingSeconds = ringSeconds; m.Hidden = true;
        Run(m, 2, null);
        m.Ring();
        for (int i = 0; i < 1000; i++)
        {
            m.Frame(0.01);
            var b = new Bounds(); m.Outline(u => u, b);
            Assert.True(b.Reach < 1.5, $"{b.Reach} wide");
        }
        Run(m, 10, null);
        Assert.NotEqual(TimeSpan.Zero, m.NextFrame); // quiet after a while, also when only hovering stops it
        m.Hidden = false;
        Run(m, 1, null);
        Assert.Equal(ringSeconds == 0 ? Alert.Timer : Alert.None, m.Showing); // nobody could hover, so now it asks again
        Run(m, 1, new(1, 720));
        Assert.Equal(Alert.None, m.Showing);
    }

    [Fact]
    public void A_missed_timer_stays_quiet_when_the_screen_changes_under_a_fullscreen_app()
    {
        var m = Start();
        m.RingSeconds = 0; m.Hidden = true; Run(m, 1, null);
        m.Ring(); Run(m, 20, null);
        int chimes = 0; m.Chime += () => chimes++;
        m.Enter(1080, 0.5); m.Hidden = true; // what the window does then
        Run(m, 20, null);
        Assert.Equal((0, Alert.None), (chimes, m.Showing));
        m.Enter(1440, 0.5); Run(m, 1, null);
        Assert.Equal(Alert.Timer, m.Showing);
    }

    [Fact]
    public void A_bubble_that_shrinks_away_from_under_the_mouse_stays_open()
    {
        var m = Start();
        m.Resize(4, new(296, 290));
        Run(m, 1, new(1, 720)); Run(m, 1, new(30, m.Items[4].Y.X)); Run(m, 0.2, new(90, m.Items[4].Y.X));
        var clear = new MousePoint(90, m.BubbleTop.X + 20);
        Run(m, 1, clear);
        Assert.Equal(4, m.Active);
        m.Resize(4, new(296, 126));
        Run(m, 3, clear);
        Assert.True(m.BubbleTop.X > clear.V + 6); // it's outside now
        Assert.Equal(4, m.Active);
        Run(m, 1, new(90, m.BubbleTop.X + 20)); // goes into it
        Run(m, 1, clear);
        Assert.False(m.Open); // and out again
    }

    [Fact]
    public void Looking_at_Claude_keeps_the_limit_warning()
    {
        var m = Start();
        m.Raise(Alert.High); m.ClearMessage(); Assert.Equal(Alert.High, m.Showing);
        m.Raise(Alert.Ask); Assert.Equal(Alert.Ask, m.Showing);
        m.ClearMessage(); Assert.Equal(Alert.High, m.Showing);
        m.ClearUsage(); Assert.Equal(Alert.None, m.Showing);
    }

    [Theory, InlineData(Alert.Done, Alert.High), InlineData(Alert.Ask, Alert.Out)]
    public void A_limit_warning_comes_back_after_a_message(Alert message, Alert warning)
    {
        foreach (bool warningFirst in new[] { true, false })
        {
            var m = Start();
            m.Raise(warningFirst ? warning : message); Run(m, 1, null);
            m.Raise(warningFirst ? message : warning); Run(m, 1.7, null);
            Assert.Equal(message, m.Showing);
            m.ClearMessage(); Run(m, 0.01, null);
            Assert.Equal(warning, m.Showing);
            Assert.InRange(m.Pill().DrainOpacity, 0, 0.2); // its flash starts over
        }
    }

    [Fact]
    public void Out_replaces_high()
    {
        var m = Start();
        m.Raise(Alert.High); m.Raise(Alert.Out); Assert.Equal(Alert.Out, m.Showing);
        m.ClearUsage(); Assert.Equal(Alert.None, m.Showing);
    }

    [Fact]
    public void Hovering_the_bar_shows_the_usage_and_ends_both()
    {
        var m = Start();
        m.Raise(Alert.High); m.Raise(Alert.Done);
        Run(m, 1, new(1, 720));
        Assert.Equal((true, 1, Alert.None), (m.Open, m.Hover, m.Showing));
        Run(m, 2, null);
        Assert.Equal((false, Alert.None), (m.Open, m.Showing));
    }

    [Fact]
    public void A_limit_warning_that_comes_while_its_open_waits_until_it_closes()
    {
        var m = Start();
        Run(m, 1, new(1, 720));
        Run(m, 0.5, new(30, m.Items[3].Y.X));
        Assert.Equal((true, 3), (m.Open, m.Hover));
        m.Raise(Alert.High); m.Raise(Alert.Done);
        Run(m, 2, null);
        Assert.Equal((false, Alert.High), (m.Open, m.Showing)); // but nobody needs to hear that Claude finished
    }

    [Fact]
    public void A_limit_warning_ends_when_the_usage_is_looked_at()
    {
        var m = Start();
        Run(m, 1, new(1, 720));
        Run(m, 0.5, new(30, m.Items[3].Y.X));
        m.Raise(Alert.High);
        Run(m, 0.5, new(30, m.Items[1].Y.X));
        Assert.Equal((1, Alert.None), (m.Hover, m.Showing));
        m.Raise(Alert.Out); // with it still open there
        Run(m, 2, null);
        Assert.Equal(Alert.None, m.Showing);
    }

    [Fact]
    public void The_mouse_stops_the_timer_in_the_settings()
    {
        var m = Start();
        m.RingSeconds = 0; m.Settings = true;
        Run(m, 2, new(150, 720));
        m.Ring();
        Run(m, 1, new(150, 720));
        Assert.Equal(Alert.Timer, m.Showing); // it was there before, so that says nothing
        double shove = 0;
        for (int i = 0; i < 100; i++) { Run(m, 0.01, new(150, 720)); shove = Math.Max(shove, m.ContentEdge - m.BubbleW.X); }
        Assert.InRange(shove, 3, 20); // it can be seen
        Run(m, 0.1, new(600, 720));
        Assert.Equal(Alert.Timer, m.Showing);
        Run(m, 0.1, new(160, 730));
        Assert.Equal(Alert.None, m.Showing);
    }

    [Fact]
    public void A_pinned_item_that_isnt_there_is_no_different_from_none()
    {
        var m = Start(); var plain = Start();
        m.Click(1); m.Items[1].Available = plain.Items[1].Available = false;
        void Same(double seconds, MousePoint? mouse)
        {
            for (int i = 0; i < seconds * 144; i++)
            {
                m.Mouse = plain.Mouse = mouse; m.Frame(1.0 / 144); plain.Frame(1.0 / 144);
                var (a, b) = (new Bounds(), new Bounds()); m.Outline(u => u, a); plain.Outline(u => u, b);
                Assert.Equal((b.Top, b.Bottom, b.Reach), (a.Top, a.Bottom, a.Reach));
            }
        }
        Same(1, null);
        m.Ring(); plain.Ring(); Same(2, null); // hops
        Same(1, new(1, 720)); Same(2, null);
        m.Carrying = plain.Carrying = true; Same(1, new(120, 720)); // leans toward a file
        Same(1, new(10, 720));
        m.Carrying = plain.Carrying = false; Same(2, null);
        m.Items[1].Available = true; Run(m, 2, null);
        Assert.Equal(1, m.Active); // back when the app is
    }

    [Fact]
    public void Draws_only_as_often_as_something_changes()
    {
        var m = Start();
        Assert.Null(m.NextFrame);
        m.Raise(Alert.High);
        Run(m, 3, null);
        Assert.Equal(TimeSpan.FromMilliseconds(33), m.NextFrame);
        m.ClearUsage();
        Run(m, 3, null);
        Assert.Null(m.NextFrame);
        m.Carrying = true;
        Assert.Equal(TimeSpan.Zero, m.NextFrame);
    }

    // Done keeps filling from the top and running out at the bottom until somebody looks, so something always moves.
    [Fact]
    public void Done_keeps_filling_and_running_out()
    {
        var m = Start();
        m.Raise(Alert.Done);
        Run(m, 2, null); // the bar is wide by now
        var full = 0; var empty = 0; double still = 0, longest = 0;
        var before = m.Pill();
        for (int i = 0; i < 60 * 60; i++)
        {
            Run(m, 1 / 60.0, null);
            var p = m.Pill();
            Assert.True(p.DrainTop >= p.Top - 1e-9 && p.DrainTop + p.DrainLength <= p.Top + p.Length + 1e-9, $"sticks out at {i}: {p}");
            if (p.DrainOpacity > 0.9 && before.DrainOpacity > 0.9) Assert.True(Math.Abs(p.DrainTop - before.DrainTop) < 8, $"jumps at {i}: {before} {p}"); // it goes back to the top unseen
            if (p.DrainLength > p.Length * 0.97 && before.DrainLength <= before.Length * 0.97) full++;
            if (p.DrainOpacity < 0.05 && before.DrainOpacity >= 0.05) empty++;
            still = Math.Abs(p.DrainTop - before.DrainTop) + Math.Abs(p.DrainLength - before.DrainLength) < 0.05 ? still + 1 / 60.0 : 0;
            longest = Math.Max(longest, still);
            before = p;
        }
        Assert.InRange(full, 29, 31); // every 2 s, for a minute
        Assert.InRange(empty, 29, 31);
        Assert.InRange(longest, 0, 0.2);
        Assert.Equal(TimeSpan.FromMilliseconds(16), m.NextFrame);
        m.ClearMessage();
        Run(m, 3, null);
        Assert.Null(m.NextFrame);
    }

    [Fact]
    public void Nothing_reacts_to_a_file_when_the_shelf_is_off()
    {
        var m = Start();
        m.Items[4].Available = false; m.Carrying = true;
        Run(m, 1, new(30, 720));
        Assert.Equal((false, 6.0), (m.Pocket, Math.Round(m.StripW.X, 2)));
    }

    [Fact]
    public void Every_panel_fits_in_the_window()
    {
        foreach (double height in new double[] { 800, 1080, 1440, 1600 })
            foreach (double up in new[] { 0.08, 0.5, 0.92 })
                foreach (int what in Enumerable.Range(-2, 8))
                {
                    var m = Start(height, up);
                    if (what == -2) m.Settings = true;
                    if (what == -1) { m.Carrying = true; }
                    if (what == 0) { m.BigMusic = true; m.Items[0].Bubble = new(276, 402); }
                    if (what >= 0) { Run(m, 1, new(1, (m.Bar.Top + m.Bar.Bottom) / 2)); m.Click(what); }
                    var place = what >= 0 ? new MousePoint(30, m.Items[what].Y.Target) : new MousePoint(6, (m.Bar.Top + m.Bar.Bottom) / 2);
                    for (int i = 0; i < 300; i++)
                    {
                        m.Mouse = place; m.Frame(1.0 / 144);
                        var b = new Bounds(); m.Outline(u => u, b);
                        Assert.True(b.Top >= 0 && b.Bottom <= height && b.Reach <= Motion.Reach, $"{height} {up} panel {what}: {b.Top} to {b.Bottom}, {b.Reach} wide");
                    }
                }
    }

    static readonly IEqualityComparer<(double, double, double)> Near = EqualityComparer<(double, double, double)>.Create(
        (a, b) => Math.Abs(a.Item1 - b.Item1) < 0.02 && Math.Abs(a.Item2 - b.Item2) < 0.02 && Math.Abs(a.Item3 - b.Item3) < 0.02, _ => 0);
}
