using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SmartSidebar;
using WindowTest;

// WindowTest <sidebar exe> <output folder> <smooth|idle|clicks|focus|desktops|look|front> [left edge of the monitor to use]
// Covers the monitor with a plain window, simulates the mouse and keyboard, prints results.
// WindowTest - - places   needs neither mouse nor focus, so it can run while somebody uses the PC.
static class Program
{
    static string exe = "", outDir = "";
    static Screen screen = null!;
    static Backdrop backdrop = null!;
    static Motion model = null!; // settles where the sidebar should be, for knowing what is inside the shape
    static int failures;

    static readonly ItemSize[] Bubbles = [new(219, 94), new(160, 94), new(160, 94), new(232, 94), new(296, 126), new(262, 94)];

    [STAThread]
    static int Main(string[] args)
    {
        (exe, outDir) = (args[0], args[1]);
        if (args[2] == "places") return Places();
        var screens = Native.AllScreens();
        screen = args.Length > 3 ? screens.Single(s => s.Left == int.Parse(args[3])) : Screens.Pick(screens, null)!;
        model = NewModel();
        Action test = args[2] switch { "smooth" => Smooth, "idle" => Idle, "clicks" => Clicks, "focus" => Focus, "desktops" => Desktops, "look" => Look, "front" => Front, _ => throw new ArgumentException(args[2]) };

        Win.SetThreadExecutionState(0x80000000 | 1 | 2); // keep the screen on while this runs
        Win.timeBeginPeriod(1);
        Win.GetCursorPos(out var mouse);
        nint front = Win.GetForegroundWindow();
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        backdrop = new Backdrop(screen);
        backdrop.Show();
        Exception? error = null;
        new Thread(() =>
        {
            try { Thread.Sleep(700); test(); Win.MoveTo(mouse.X, mouse.Y); }
            catch (Exception e) { error = e; }
            app.Dispatcher.Invoke(() => { if (Win.GetForegroundWindow() == backdrop.Handle) Win.SetForegroundWindow(front); app.Shutdown(); });
        }).Start();
        app.Run();
        if (error != null) Console.WriteLine("STOPPED: " + error);
        return error != null ? 2 : failures > 0 ? 1 : 0;
    }

    static Motion NewModel() => new(Bubbles, (screen.Bottom - screen.Top) / screen.Scale, 0.5);
    static void Check(bool ok, string what) { if (!ok) failures++; Console.WriteLine((ok ? "pass  " : "FAIL  ") + what); }

    static void Move(double u, double v) => Win.MoveTo(screen.Right - 1 - u * screen.Scale, screen.Top + v * screen.Scale);
    static double MidV => (screen.Bottom - screen.Top) / screen.Scale / 2;
    static double ItemV(int i) => model.Items[i].Y.Target;
    static void Away() { Move(900, MidV); Thread.Sleep(1300); }
    static void OpenAt(int item) { Move(1, MidV); Thread.Sleep(150); Move(34, ItemV(item)); Thread.Sleep(1300); }

    sealed class Sidebar : IDisposable
    {
        public readonly Process Process;
        public readonly nint Window;
        public Sidebar(params string[] more)
        {
            string file = Path.Combine(outDir, "settings.json");
            new Settings(Monitor: screen.Id).Save(file);
            Process = Process.Start(exe, ["--settings", file, .. more]);
            Window = Win.WindowOf(Process, "Smart Sidebar");
            Thread.Sleep(1200);
        }
        public void Dispose()
        {
            Win.PostMessageW(Window, 0x10, 0, 0); // WM_CLOSE
            if (!Process.WaitForExit(5000)) { Process.Kill(); throw new InvalidOperationException("The sidebar didn't close by itself"); }
        }
    }

    // ---------- side, height, monitor ----------
    static int Places()
    {
        var screens = Native.AllScreens();
        foreach (var s in screens) Console.WriteLine($"{s.Right - s.Left}x{s.Bottom - s.Top} at {s.Left},{s.Top}, scale {s.Scale}{(s.Primary ? ", primary" : "")}: {s.Id}");
        Check(screens.Select(s => s.Id).Distinct().Count() == screens.Count, "every monitor has its own id");
        var tries = new List<Settings> { new(), new(Side.Left), new(Side.Left, 0.25), new(Side.Right, 0.75), new(Side.Right, 0.92), new(Monitor: "gone"), new() };
        tries.InsertRange(5, screens.Where(s => !s.Primary).SelectMany(s => new Settings[] { new(Monitor: s.Id), new(Side.Left, 0.5, s.Id) }));

        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new SidebarWindow(tries[0], 0, null);
        window.Show();
        nint handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        new Thread(() =>
        {
            foreach (var t in tries)
            {
                app.Dispatcher.Invoke(() => window.Apply(t));
                Thread.Sleep(1800);
                var s = Screens.Pick(screens, t.Monitor)!;
                var bar = new Motion(Bubbles, (s.Bottom - s.Top) / s.Scale, t.Up).Bar;
                Check(BarIsAt(handle, s, t.Side, bar, out string seen), $"{t.Side}, {t.Up}, {(t.Monitor == null ? "primary" : t.Monitor == "gone" ? "monitor that's gone" : $"monitor at {s.Left}")}: {seen}");
            }
            app.Dispatcher.Invoke(app.Shutdown);
        }).Start();
        app.Run();
        return failures > 0 ? 1 : 0;
    }

    // Along the bar every pixel is black and belongs to the sidebar. Past its curves nothing does.
    static bool BarIsAt(nint window, Screen s, Side side, (double Top, double Bottom) bar, out string seen)
    {
        int x = side == Side.Right ? s.Right - 3 : s.Left + 2, top = s.Top + (int)((bar.Top + 2) * s.Scale), length = (int)((bar.Bottom - bar.Top - 4) * s.Scale);
        var px = new byte[length * 4];
        Win.Picture(x, top, 1, length).CopyPixels(px, 4, 0);
        int black = Enumerable.Range(0, length).Count(i => px[i * 4] + px[i * 4 + 1] + px[i * 4 + 2] == 0);
        int owned = Enumerable.Range(0, length).Count(i => Win.WindowAt(x, top + i) == window);
        int past = (int)((Motion.Curve + 4) * s.Scale);
        bool clear = Win.WindowAt(x, top - past) != window && Win.WindowAt(x, top + length + past) != window;
        seen = $"{black} of {length} pixels black, {owned} answer as the sidebar, {(clear ? "nothing" : "SOMETHING")} past its ends";
        return black == length && owned == length && clear;
    }

    // ---------- smoothness ----------
    static void Smooth()
    {
        string csv = Path.Combine(outDir, "frames.csv");
        Away();
        var parts = new List<(string Name, long From, long To, double Cpu)>();
        List<(long Time, int Frames)> presents;
        using (var log = new PresentLog(screen.Left, screen.Top))
        {
            using (var bar = new Sidebar("--frames", csv))
            {
                void Part(string name, Action what)
                {
                    var cpu = bar.Process.TotalProcessorTime; long from = Stopwatch.GetTimestamp();
                    what();
                    long to = Stopwatch.GetTimestamp(); bar.Process.Refresh();
                    parts.Add((name, from, to, (bar.Process.TotalProcessorTime - cpu) / Stopwatch.GetElapsedTime(from, to) * 100));
                }
                Part("nothing happening", () => Thread.Sleep(2000));
                Part("sliding", () =>
                {
                    Move(1, MidV); Thread.Sleep(100);
                    var clock = Stopwatch.StartNew();
                    while (clock.Elapsed.TotalSeconds < 10) { Move(34, MidV + 215 * Math.Sin(clock.Elapsed.TotalSeconds * 2 * Math.PI / 2.2)); Thread.Sleep(1); }
                });
                Away();
                Part("opening and closing", () => { for (int i = 0; i < 8; i++) { Move(1, MidV); Thread.Sleep(100); Move(34, ItemV(i % 6)); Thread.Sleep(450); Move(900, MidV); Thread.Sleep(900); } });
            }
            presents = log.Presents;
            if (log.Failure != null) throw log.Failure;
        }
        // stretches where the app was drawing, split where it stopped on purpose
        var runs = new List<List<long>> { new() };
        foreach (long t in File.ReadLines(csv).Select(long.Parse)) if (t == 0) runs.Add([]); else runs[^1].Add(t);
        foreach (var (name, from, to, cpu) in parts)
        {
            Console.WriteLine($"{name}: CPU {cpu:F1}% of one core");
            var mine = runs.Select(r => r.Where(t => t >= from && t <= to).ToList()).Where(r => r.Count > 20).ToList();
            Report("  app drew       ", mine, null);
            foreach (var r in mine)
                for (int k = 1; k < r.Count; k++)
                    if (Stopwatch.GetElapsedTime(r[k - 1], r[k]).TotalMilliseconds is > 8 and var ms)
                        Console.WriteLine($"    {ms:F1} ms gap, {Stopwatch.GetElapsedTime(from, r[k]).TotalSeconds:F2} s into this part, frame {k} after waking up");
            Report("  reached screen ", [.. mine.Select(r => presents.Where(p => p.Time >= r[0] && p.Time <= r[^1]).Select(p => p.Time).ToList())],
                mine.Sum(r => presents.Where(p => p.Time > r[0] && p.Time <= r[^1]).Sum(p => p.Frames)));
            if (mine.Count == 0) Console.WriteLine($"  frames on screen: {presents.Count(p => p.Time >= from && p.Time <= to)}");
        }
    }

    static void Report(string label, List<List<long>> runs, int? counted)
    {
        var gaps = runs.SelectMany(r => r.Zip(r.Skip(1), (a, b) => (b - a) * 1000.0 / Stopwatch.Frequency)).Order().ToArray();
        if (gaps.Length == 0) return;
        double At(double q) => gaps[(int)((gaps.Length - 1) * q)];
        Console.WriteLine($"{label} {gaps.Length / gaps.Sum() * 1000:F0} fps | gap ms: median {At(.5):F2}, 95% {At(.95):F2}, 99% {At(.99):F2}, worst {gaps[^1]:F1} | over 5 ms: {100.0 * gaps.Count(g => g > 5) / gaps.Length:F1}%, over 10 ms: {gaps.Count(g => g > 10)}"
            + (counted is { } n ? $" | Windows counted {n} frames, recorder saw {gaps.Length}" : ""));
    }

    // ---------- idle ----------
    static void Idle()
    {
        Away();
        using var bar = new Sidebar();
        OpenAt(3); Away(); // it must go quiet after being used, not only from a fresh start
        Thread.Sleep(2000); bar.Process.Refresh();
        var cpu = bar.Process.TotalProcessorTime; var clock = Stopwatch.StartNew();
        while (clock.Elapsed.TotalMinutes < 5) { Thread.Sleep(1000); Win.CheckAlone(); }
        bar.Process.Refresh();
        var used = bar.Process.TotalProcessorTime - cpu;
        Check(used / clock.Elapsed < 0.001, $"idle for {clock.Elapsed.TotalSeconds:F0} s used {used.TotalMilliseconds:F0} ms of CPU ({used / clock.Elapsed * 100:F3}% of one core), memory {bar.Process.PrivateMemorySize64 / 1048576} MB");
    }

    // ---------- click-through ----------
    static void Clicks()
    {
        using var bar = new Sidebar();
        Away();
        Try("closed", null);
        foreach (int i in new[] { 0, 3, 4, 5 }) Try($"open on item {i + 1}", i);

        void Try(string state, int? item)
        {
            var shape = ModelShape(item);
            // points 3 px either side of the outline, all the way around, plus a few far out
            var points = new List<(Point P, bool Inside)>();
            var flat = shape.GetFlattenedPathGeometry(0.05, ToleranceType.Absolute);
            double total = 0;
            foreach (var figure in flat.Figures)
            {
                var all = figure.Segments.SelectMany(s => s switch { PolyLineSegment p => p.Points.ToArray(), LineSegment l => [l.Point], _ => throw new InvalidOperationException(s.ToString()) }).Prepend(figure.StartPoint).ToArray();
                for (int k = 0; k + 1 < all.Length; k++)
                {
                    var d = all[k + 1] - all[k]; if (d.Length == 0) continue;
                    total += d.Length; if (total < 23) continue;
                    total = 0; d.Normalize(); var mid = all[k] + (all[k + 1] - all[k]) / 2; var n = new Vector(-d.Y, d.X);
                    foreach (var p in new[] { mid + 3 * n, mid - 3 * n })
                        if (p.X < 0 && p.X > -395) points.Add((p, shape.FillContains(p)));
                }
            }
            points.AddRange([(new(-40, 60), false), (new(-200, 1300), false), (new(-380, 760), false)]);
            int wrongThrough = 0, wrongBlocked = 0;
            foreach (var (p, inside) in points)
            {
                if (item is { } i) OpenAt(i); else Away();
                int before = backdrop.Dispatcher.Invoke(() => backdrop.Clicks.Count);
                Move(-p.X - 1, p.Y); Win.Click(); Thread.Sleep(60);
                bool through = backdrop.Dispatcher.Invoke(() => backdrop.Clicks.Count) > before;
                if (through && inside) { wrongThrough++; Console.WriteLine($"      went through the body at {p}"); }
                if (!through && !inside) { wrongBlocked++; Console.WriteLine($"      was blocked outside the body at {p}"); }
            }
            Check(wrongThrough + wrongBlocked == 0, $"{state}: {points.Count(x => !x.Inside)} clicks outside went through, {points.Count(x => x.Inside)} inside were caught (wrong: {wrongBlocked} and {wrongThrough})");
        }
    }

    static StreamGeometry ModelShape(int? item) // x runs from -400 to 0, the screen edge
    {
        var m = NewModel();
        void Run(double seconds) { for (int i = 0; i < seconds * 240; i++) m.Frame(1.0 / 240); }
        if (item is { } n) { m.Mouse = new(1, MidV); Run(0.2); m.Mouse = new(34, ItemV(n)); Run(5); }
        var g = new StreamGeometry();
        using (var c = g.Open()) m.Outline(u => -u, new Pen(c));
        return g;
    }
    readonly struct Pen(StreamGeometryContext c) : IPath
    {
        public void Move(double x, double y) => c.BeginFigure(new(x, y), true, true);
        public void Line(double x, double y) => c.LineTo(new(x, y), false, false);
        public void Curve(double x1, double y1, double x2, double y2, double x, double y) => c.BezierTo(new(x1, y1), new(x2, y2), new(x, y), false, false);
        public void Close() { }
    }

    // ---------- focus ----------
    static void Focus()
    {
        using var bar = new Sidebar();
        Away();
        backdrop.Dispatcher.Invoke(() => { backdrop.Activate(); backdrop.Text.Focus(); });
        Move(1200, MidV); Win.Click(); Thread.Sleep(300);
        backdrop.Dispatcher.Invoke(() => backdrop.Text.Focus());
        if (Win.GetForegroundWindow() != backdrop.Handle) throw new InvalidOperationException("The test window didn't get focus, so this proves nothing");
        const string typed = "the quick brown fox jumps over the lazy dog 0123456789 ";
        string want = ""; int lostFront = 0;
        for (int i = 0; i < 330; i++)
        {
            if (Win.GetForegroundWindow() != backdrop.Handle) { lostFront++; break; } // never type into somebody else's window
            char c = typed[i % typed.Length]; Win.Type(c); want += c;
            switch (i % 33) // open, click around the strip and bubble, leave, ten times over
            {
                case 2: Move(1, MidV); break;
                case 4: Win.Click(); break;
                case 8: Move(34, ItemV(i / 33 % 6)); break;
                case 12: Win.Click(); break;
                case 18: Move(150, ItemV(i / 33 % 6)); break;
                case 21: Win.Click(); break;
                case 24: Move(900, MidV); break;
            }
            Thread.Sleep(30);
        }
        Thread.Sleep(300);
        string got = backdrop.Dispatcher.Invoke(() => backdrop.Text.Text);
        Check(lostFront == 0, "the test window stayed in front through 30 clicks on the sidebar");
        Check(got == want, $"typed {want.Length} characters, {got.Length} arrived" + (got == want ? ", all the same" : ""));
    }

    // ---------- staying on top, hiding for fullscreen ----------
    static void Front()
    {
        using var bar = new Sidebar();
        Away();
        Window? other = null;
        void On(Action<Window> what) { backdrop.Dispatcher.Invoke(() => what(other!)); Thread.Sleep(1500); }
        void Shows(bool want, string when)
        {
            bool there = BarIsAt(bar.Window, screen, Side.Right, model.Bar, out string seen);
            Check(there == want, $"{when}: {(want ? "bar shows" : "bar is gone")} ({seen})");
        }
        double w = (screen.Right - screen.Left) / screen.Scale, h = (screen.Bottom - screen.Top) / screen.Scale, x = screen.Left / screen.Scale, y = screen.Top / screen.Scale;
        void Full(Window o) { o.WindowStyle = WindowStyle.None; o.ResizeMode = ResizeMode.NoResize; (o.Left, o.Top, o.Width, o.Height) = (x, y, w, h); }
        void Small(Window o) { (o.Width, o.Height, o.Left, o.Top) = (900, 700, x + w - 900, y + h / 2 - 350); }
        void New(bool topmost)
        {
            backdrop.Dispatcher.Invoke(() => { other = new Window { Title = "Smart Sidebar other", Topmost = topmost, Background = Brushes.SteelBlue, WindowStartupLocation = WindowStartupLocation.Manual }; Small(other); other.Show(); other.Activate(); });
            Thread.Sleep(1500);
        }
        Shows(true, "at the start");
        New(topmost: true); Shows(true, "always-on-top window opened over it");
        On(Full); Shows(false, "that window went fullscreen");
        On(Small); Shows(true, "and back to normal size");
        On(o => o.Close());
        backdrop.Dispatcher.Invoke(() => backdrop.Topmost = false);
        New(topmost: false); On(Full); Shows(false, "normal window went fullscreen");
        On(o => o.WindowState = WindowState.Minimized); Shows(true, "fullscreen window minimized");
        On(o => { o.WindowState = WindowState.Normal; o.Activate(); }); Shows(false, "and restored");
        On(o => o.Close()); Shows(true, "fullscreen window closed");
        New(topmost: false); On(o => o.WindowState = WindowState.Maximized); Shows(true, "window maximized");
        On(o => o.Close());
        Win.Chord(0x5B, 0x09); Thread.Sleep(1500); Win.Chord(0x5B, 0x09); Thread.Sleep(1500); // Windows + Tab
        Shows(true, "Task View opened and closed");
    }

    // ---------- virtual desktops ----------
    static void Desktops()
    {
        var manager = Win.Desktops();
        Guid start = Win.CurrentDesktop; var all = Win.AllDesktops;
        Console.WriteLine($"{all.Length} desktops, on number {Array.IndexOf(all, start) + 1}");
        nint target = 0; Window? window = null;
        backdrop.Dispatcher.Invoke(() =>
        {
            window = new Window { Title = "Smart Sidebar target", Width = 500, Height = 300, Left = screen.Left / screen.Scale + 300, Top = 300, ShowActivated = false, Background = Brushes.SteelBlue };
            window.Show();
            backdrop.Topmost = false; // two always-on-top windows would fight, whichever was used last wins
            target = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        });
        try
        {
            using var bar = new Sidebar("--open", target.ToString());
            foreach (var d in all)
            {
                Win.SwitchTo(d); Thread.Sleep(600);
                bool onTop = BarIsAt(bar.Window, screen, Side.Right, model.Bar, out string seen);
                Check(onTop && !Win.Cloaked(bar.Window), $"bar shows on desktop {Array.IndexOf(all, d) + 1} ({seen})");
            }
            foreach (var there in all.Where(d => d != start))
            {
                Win.SwitchTo(start);
                backdrop.Dispatcher.Invoke(() => manager.MoveWindowToDesktop(target, there));
                Thread.Sleep(500);
                OpenAt(1);
                if (!Win.IsUnderMouse(bar.Window)) throw new InvalidOperationException("Something covers the sidebar, not clicking");
                Win.Click(); Thread.Sleep(1500);
                string name = $"desktop {Array.IndexOf(all, there) + 1}";
                Check(Win.CurrentDesktop == there, $"clicking the icon went to {name}");
                Check(backdrop.Dispatcher.Invoke(() => manager.GetWindowDesktopId(target)) == there, $"the window stayed on {name}");
                Check(Win.GetForegroundWindow() == target, "and it has focus");
                Away();
            }
        }
        finally { Win.SwitchTo(start); backdrop.Dispatcher.Invoke(() => window!.Close()); }
        Check(Win.CurrentDesktop == start, "back on the desktop it started on");
    }

    // ---------- look ----------
    static void Look()
    {
        using var bar = new Sidebar();
        foreach (var (name, item) in new (string, int?)[] { ("idle", null), ("music", 0), ("system", 3), ("shelf", 4), ("timer", 5) })
        {
            if (item is { } i) OpenAt(i); else Away();
            Thread.Sleep(1500);
            int w = (int)(400 * screen.Scale);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(Win.Picture(screen.Right - w, screen.Top, w, screen.Bottom - screen.Top)));
            using var file = File.Create(Path.Combine(outDir, $"look-{name}.png"));
            png.Save(file);
        }
        Console.WriteLine("saved pictures");
    }
}
