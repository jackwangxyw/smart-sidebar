using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SmartSidebar;
using WindowTest;
using Backdrop = WindowTest.Backdrop;

// WindowTest <sidebar exe, or - for pretend data> <output folder> <smooth|idle|clicks|focus|desktops|look|front|use|explorer|real|finish|soak|ticking|shelf|dies> [left edge of the monitor to use]
// Covers the monitor with a plain window, simulates the mouse and keyboard, prints results.
// WindowTest - - bench --panel on   runs the sidebar with pretend data and a panel to set things off.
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
        if (args[2] == "bench") return Bench.Run(args);
        var screens = Native.AllScreens();
        screen = args.Length > 3 ? screens.Single(s => s.Left == int.Parse(args[3])) : Screens.Pick(screens, null)!;
        model = NewModel();
        Action test = args[2] switch { "smooth" => Smooth, "idle" => Idle, "clicks" => Clicks, "focus" => Focus, "desktops" => Desktops, "look" => Look, "front" => Front, "use" => Use, "explorer" => Explorer, "real" => Real, "finish" => Finish, "soak" => Soak, "ticking" => Ticking, "shelf" => ShelfSizes, "dies" => MusicDies, "volume" => Volume, _ => throw new ArgumentException(args[2]) };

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
            try { Thread.Sleep(700); Activate(); test(); Win.MoveTo(mouse.X, mouse.Y); }
            catch (Exception e) { error = e; }
            finally { Win.Release(); } // never leave the button held down
            app.Dispatcher.Invoke(() => { if (Win.GetForegroundWindow() == backdrop.Handle) Win.SetForegroundWindow(front); app.Shutdown(); });
        }).Start();
        app.Run();
        if (error != null) Console.WriteLine("STOPPED: " + error);
        return error != null ? 2 : failures > 0 ? 1 : 0;
    }

    // Windows doesn't always let a program put itself in front. A click does.
    static void Activate()
    {
        if (Win.GetForegroundWindow() == backdrop.Handle) return;
        Move(900, MidV); Thread.Sleep(200);
        if (Win.WindowAt(screen.Right - 1 - (int)(900 * screen.Scale), screen.Top + (int)(MidV * screen.Scale)) != backdrop.Handle) throw new InvalidOperationException("Something covers the test window");
        Win.Click(); Thread.Sleep(500);
        if (Win.GetForegroundWindow() != backdrop.Handle) throw new InvalidOperationException("The test window doesn't come to the front");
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
        public Sidebar(params string[] more) : this(new Settings(), more) { }
        public Sidebar(Settings settings, params string[] more)
        {
            string file = Path.Combine(outDir, "settings.json");
            (settings with { Monitor = screen.Id }).Save(file);
            Process = exe == "-" ? Process.Start(Environment.ProcessPath!, ["-", "-", "bench", "--settings", file, .. more]) : Process.Start(exe, ["--settings", file, .. more]);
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
        var window = new SidebarWindow(tries[0], new(() => 0), new(() => 0));
        window.Show();
        nint handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        new Thread(() =>
        {
            foreach (var t in tries)
            {
                app.Dispatcher.Invoke(() => window.Change(t));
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
        int past = (int)((Motion.Curve + 6) * s.Scale); // the light line on dark windows is up to 2 px past the curve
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

    // A running timer redraws its pill twice a second with the bar closed. Everything else about it is out of sight. Five items, Codex isn't there.
    static void Ticking()
    {
        using var bar = new Sidebar("--frames", Path.Combine(outDir, "frames.csv"));
        void Cpu(string what)
        {
            bar.Process.Refresh(); var cpu = bar.Process.TotalProcessorTime; Thread.Sleep(20_000); bar.Process.Refresh();
            Console.WriteLine($"      {what}: {(bar.Process.TotalProcessorTime - cpu).TotalMilliseconds / 200:F2}% of one core");
        }
        Cpu("closed");
        double row = ItemV(5) - 43;
        Move(1, MidV); Thread.Sleep(150); Move(34, row); Thread.Sleep(1200);
        Move(68 + 262 - 229, row + 20); Thread.Sleep(200); Win.Click(); Thread.Sleep(1000); Picture("ticking-open");
        Cpu("timer running, open");
        Away(); Thread.Sleep(1500); Picture("ticking"); Cpu("timer running, closed");
    }

    // Opens everything again and again for 10 minutes. Memory and handles must level off.
    static void Soak()
    {
        using var bar = new Sidebar();
        double megabytes = 0, handles = 0;
        for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalMinutes < 10;)
        {
            for (var minute = Stopwatch.StartNew(); minute.Elapsed.TotalMinutes < 1;)
            {
                Move(1, MidV); Thread.Sleep(150);
                for (int i = 1; i < 6; i++) { Move(34, ItemV(i) + (i < 2 ? 43 : -43)); Thread.Sleep(350); }
                Move(34, ItemV(0) + 43); Thread.Sleep(350);
                Move(900, MidV); Thread.Sleep(700);
            }
            bar.Process.Refresh();
            var (m, h) = (bar.Process.PrivateMemorySize64 / 1048576.0, bar.Process.HandleCount);
            if (clock.Elapsed.TotalMinutes is > 3 and < 4.5) (megabytes, handles) = (m, h);
            Console.WriteLine($"      {clock.Elapsed.TotalMinutes:F0} min: {m:F0} MB, {h} handles, {Win.GetGuiResources(bar.Process.Handle, 0)} GDI, {Win.GetGuiResources(bar.Process.Handle, 1)} USER, {bar.Process.TotalProcessorTime.TotalSeconds:F0} s CPU");
            if (clock.Elapsed.TotalMinutes > 9.5) Check(m < megabytes * 1.15 && h < handles * 1.1, "memory and handles levelled off");
        }
    }

    // ---------- click-through ----------
    static void Clicks()
    {
        using var bar = new Sidebar();
        Away();
        Try("closed", null);
        foreach (int i in new[] { 1, 3, 4, 5 }) Try($"open on item {i + 1}", i);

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
                Move(-p.X - 1, p.Y);
                bool through;
                if (inside) { Thread.Sleep(60); through = !Win.IsUnderMouse(bar.Window); } // a click would press buttons
                else { Win.Click(); Thread.Sleep(60); through = backdrop.Dispatcher.Invoke(() => backdrop.Clicks.Count) > before; }
                if (through && inside) { wrongThrough++; Console.WriteLine($"      went through the body at {p}"); }
                if (!through && !inside) { wrongBlocked++; Console.WriteLine($"      was blocked outside the body at {p}"); }
            }
            Check(wrongThrough + wrongBlocked == 0, $"{state}: {points.Count(x => !x.Inside)} clicks outside went through, {points.Count(x => x.Inside)} points inside belong to the sidebar (wrong: {wrongBlocked} and {wrongThrough})");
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
                if (!onTop) Picture($"desktops-{Array.IndexOf(all, d) + 1}");
                Check(onTop && !Win.Cloaked(bar.Window), $"bar shows on desktop {Array.IndexOf(all, d) + 1} ({seen})");
            }
            foreach (var there in all.Where(d => d != start))
            {
                Win.SwitchTo(start);
                backdrop.Dispatcher.Invoke(() => manager.MoveWindowToDesktop(target, there));
                Thread.Sleep(500);
                OpenAt(1);
                if (!Win.IsUnderMouse(bar.Window)) throw new InvalidOperationException("Something covers the sidebar, not clicking");
                Move(68 + 16 + 33, ItemV(1) + 15); Thread.Sleep(400); // the Open button of Claude's bubble
                Win.Click(); Thread.Sleep(1500);
                string name = $"desktop {Array.IndexOf(all, there) + 1}";
                Check(Win.CurrentDesktop == there, $"Open went to {name}");
                Check(backdrop.Dispatcher.Invoke(() => manager.GetWindowDesktopId(target)) == there, $"the window stayed on {name}");
                Check(Win.GetForegroundWindow() == target, "and it has focus");
                Away();
            }
        }
        finally { Win.SwitchTo(start); backdrop.Dispatcher.Invoke(() => window!.Close()); }
        Check(Win.CurrentDesktop == start, "back on the desktop it started on");
    }

    // ---------- dragging files ----------
    static void Glide(double u, double v, double seconds)
    {
        Win.GetCursorPos(out var p);
        double u0 = (screen.Right - 1 - p.X) / screen.Scale, v0 = (p.Y - screen.Top) / screen.Scale;
        for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < seconds; Thread.Sleep(4)) { double t = clock.Elapsed.TotalSeconds / seconds; Move(u0 + (u - u0) * t, v0 + (v - v0) * t); }
        Move(u, v);
    }

    static void Picture(string name)
    {
        int w = (int)(400 * screen.Scale);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(Win.Picture(screen.Right - w, screen.Top, w, screen.Bottom - screen.Top)));
        using var file = File.Create(Path.Combine(outDir, $"look-{name}.png"));
        png.Save(file);
    }

    static Settings Saved => JsonSettings(Path.Combine(outDir, "settings.json"));
    static Settings JsonSettings(string path) { var s = Settings.Load(path, out bool damaged); if (damaged) throw new InvalidOperationException("The sidebar wrote a damaged settings file"); return s; }

    // A real Explorer window on a temporary folder, and a file dragged out of it.
    static void Explorer()
    {
        string folder = Directory.CreateTempSubdirectory("smart-sidebar-explorer-").FullName, file = Path.Combine(folder, "test part.step");
        File.WriteAllText(file, "x");
        Process.Start("explorer.exe", folder);
        nint window = 0;
        for (int i = 0; i < 100 && window == 0; i++) { Thread.Sleep(100); window = Win.FindTitled(Path.GetFileName(folder)); }
        if (window == 0) throw new InvalidOperationException("Explorer didn't open");
        try
        {
            backdrop.Dispatcher.Invoke(() => backdrop.Topmost = false);
            Native.PlaceOnTop(window, new(screen.Left + 200, screen.Top + 300, screen.Left + 1300, screen.Top + 1000));
            Thread.Sleep(1500);
            var item = System.Windows.Automation.AutomationElement.FromHandle(window).FindFirst(System.Windows.Automation.TreeScope.Descendants,
                new System.Windows.Automation.AndCondition(new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.NameProperty, "test part.step"),
                    new System.Windows.Automation.PropertyCondition(System.Windows.Automation.AutomationElement.ControlTypeProperty, System.Windows.Automation.ControlType.ListItem)))
                ?? throw new InvalidOperationException("Explorer doesn't show the file");
            var r = item.Current.BoundingRectangle;
            using var bar = new Sidebar();
            Win.MoveTo(r.Left + r.Width / 2, r.Top + r.Height / 2); Thread.Sleep(300);
            if (!Win.Belongs(window)) throw new InvalidOperationException("Something covers the Explorer window, not dragging");
            Win.Press(); Thread.Sleep(150);
            Glide(700, MidV - 100, 0.5); Glide(120, MidV - 30, 0.6); Thread.Sleep(400); Picture("explorer-near");
            Glide(4, MidV, 0.4); Thread.Sleep(700); Picture("explorer-pocket");
            Glide(50, MidV, 0.3); Win.Release(); Thread.Sleep(350); Picture("explorer-landed");
            Thread.Sleep(1800);
            Check(Saved.Shelf is [var kept] && kept == file, $"the file from Explorer is on the shelf: {string.Join(", ", Saved.Shelf ?? [])}");
            Check(File.Exists(file), "and still in its folder");
            Away();
        }
        finally { Win.PostMessageW(window, 0x10, 0, 0); Thread.Sleep(500); Directory.Delete(folder, true); }
    }

    // ---------- using it ----------
    static void Use()
    {
        double gear = ItemV(5) + 63 + 34, settings = MidV - Motion.SettingsSize.H / 2;
        void Press(double u, double v, int wait = 900) { Move(u, v); Thread.Sleep(200); Win.Click(); Thread.Sleep(wait); }
        void Drag(double u0, double v0, double u1, double v1) { Move(u0, v0); Thread.Sleep(200); Win.Press(); Thread.Sleep(80); Glide(u1, v1, 0.4); Thread.Sleep(80); Win.Release(); Thread.Sleep(700); }
        string file = Path.Combine(outDir, "dropped.step"); File.WriteAllText(file, "x");
        using var bar = new Sidebar();
        double R(double x) => 340 - x; // x inside the settings panel

        // settings
        OpenAt(5); Press(Motion.GearU, gear);
        Press(R(87), settings + 36);
        Drag(R(100), settings + 68 + 16 + 5 * 32, R(100), settings + 68 + 10);
        Check(Saved.FullOrder[0] == ItemId.Timer, $"dragged the timer to the top: {string.Join(" ", Saved.FullOrder)}"); Picture("use-order");
        Drag(R(100), settings + 68 + 16, R(100), settings + 68 + 300);
        Check(Saved.FullOrder.SequenceEqual(Enum.GetValues<ItemId>()), $"and back down: {string.Join(" ", Saved.FullOrder)}");
        Press(R(100), settings + 68 + 16 + 2 * 32); Check(!Saved.IsOn(ItemId.Codex), "turned Codex off");
        Press(R(40), settings + 36);
        bool Panel(double v) => Win.WindowAt((int)(screen.Right - 1 - R(170) * screen.Scale), (int)(screen.Top + v * screen.Scale)) == bar.Window;
        Move(R(170), settings + 219); Thread.Sleep(200); Win.Press(); Thread.Sleep(80); Glide(R(60), settings + 219, 0.4); Thread.Sleep(400);
        Check(Panel(settings + 4), "the settings held still while the slider was dragged"); Picture("use-holding");
        Win.Release(); Thread.Sleep(900);
        Check(!Panel(settings + 4), "and moved once it was let go"); double low = Saved.Up;
        Check(low is > 0.08 and < 0.3, $"dragged the height slider down to {low}"); Picture("use-low");
        Away(); Thread.Sleep(500);
        double tall = (screen.Bottom - screen.Top) / screen.Scale, moved = Math.Min(tall * (1 - low), tall - 235 - 82) - 218; // five items are left, so the strip is 470 long
        Press(R(150), moved + 68 + 24 + 75 + 18); // "Halfway"
        Check(Saved.Up == 0.5, $"clicked Halfway: {Saved.Up}");
        Press(R(90), settings + 68 + 24 + 18, 2500); Check(Saved.Side == Side.Left, "clicked Left");
        Check(Win.WindowAt(screen.Left + 100, (screen.Top + screen.Bottom) / 2) == bar.Window, "the settings came back on the left side");
        double L(double x) => (screen.Right - screen.Left) / screen.Scale - 1 - x;
        Press(L(240), settings + 68 + 24 + 18, 2500); Check(Saved.Side == Side.Right, "clicked Right");
        Move(R(150), settings + 250); Thread.Sleep(200); Win.Scroll(-3); Thread.Sleep(120); Picture("use-gliding"); Thread.Sleep(700); Picture("use-page-scrolled"); Win.Scroll(3); Thread.Sleep(700);
        Press(R(302), settings + 36); Away();

        // timer: scroll, start, and the pill
        double TimerRow() => ItemV(4) + 43; // five items now, so the last one sits half a row higher
        Move(1, MidV); Thread.Sleep(150); Move(34, TimerRow()); Thread.Sleep(1200);
        Win.Scroll(3); Thread.Sleep(700); Picture("use-scrolled");
        Press(68 + 262 - 229, TimerRow() + 20); Thread.Sleep(1200); Picture("use-running"); Away(); Thread.Sleep(600); Picture("use-pill");
        Check(Saved.BigMusic == false, "music is small");

        // a file in, then out again
        backdrop.Dispatcher.Invoke(() => backdrop.DragFiles = [file]);
        Move(900, MidV - 200); Win.Press(); Thread.Sleep(100); Glide(700, MidV - 150, 0.3); Glide(120, MidV - 30, 0.5); Thread.Sleep(300); Picture("use-near");
        Glide(4, MidV, 0.3); Thread.Sleep(600); Glide(50, MidV, 0.2); Picture("use-pocket"); Win.Release();
        for (int i = 0; i < 6; i++) { Thread.Sleep(150); Picture($"use-swallow{i}"); }
        Thread.Sleep(1200);
        Check(Saved.Shelf is [var kept] && kept == file, $"the dropped file is on the shelf: {string.Join(", ", Saved.Shelf ?? [])}");
        Check(File.Exists(file), "and still where it was");
        backdrop.Dispatcher.Invoke(() => backdrop.DragFiles = []);
        Away(); Move(1, MidV); Thread.Sleep(150); double shelf = ItemV(3) + 43; Move(34, shelf); Thread.Sleep(1200); Picture("use-shelf");
        Move(68 + 174 - 45, shelf); Thread.Sleep(300); Win.Press(); Thread.Sleep(100); Glide(900, MidV, 0.6); Thread.Sleep(200); Win.Release(); Thread.Sleep(1200);
        Check(backdrop.Dispatcher.Invoke(() => backdrop.Received.ToArray()) is [var got] && got == file, "dragged it out into another window");
        Check(Saved.Shelf is not { Length: > 0 }, "and it left the shelf");
        Check(File.Exists(file), "and still where it was");
    }

    // The real shelf with more and more files, pinned and open, on both sides. Nothing else is on the strip.
    static void ShelfSizes()
    {
        string folder = Directory.CreateTempSubdirectory("smart-sidebar-shelf-").FullName;
        string Make(int i, string name) { string path = Path.Combine(folder, name); File.WriteAllText(path, "x"); File.SetCreationTime(path, DateTime.Now.AddMinutes(i - 60)); File.SetLastWriteTime(path, DateTime.Now.AddMinutes(i - 60)); return path; }
        ItemId[] others = [.. Enum.GetValues<ItemId>().Where(i => i != ItemId.Shelf)];
        double Width()
        {
            int n = (int)(400 * screen.Scale), y = screen.Top + (int)(MidV * screen.Scale);
            return Enumerable.Range(0, n).Count(x => Win.WindowAt(screen.Right - 1 - x, y) == shelfWindow) / screen.Scale;
        }
        void Pin() { Move(1, MidV); Thread.Sleep(150); Move(34, MidV); Thread.Sleep(900); Win.Click(); Thread.Sleep(300); }
        try
        {
            string[] names = ["hinge v4.step", "Unit 5 FRQ.pdf", "logs.zip", "notes.txt", "a rather long name for a file.xlsx", "robot.stl", "b.csv", "c.png", "d.docx", "e.7z", "f.mp4", "g.ino", "h.cpp", "i.py"];
            string[] files = [.. names.Select((f, i) => Make(i, f))];
            foreach (int count in new[] { 1, 2, 3, 4, 5, 8, 14 })
                using (var bar = new Sidebar(new Settings(Downloads: false, Screenshots: false, Off: others, Shelf: files[..count])))
                {
                    shelfWindow = bar.Window;
                    Pin(); Picture($"shelf-open{count:00}"); Away(); Picture($"shelf-pinned{count:00}");
                    double wide = Width();
                    Check(count is < 4 or 5 ? wide < 250 : wide > 290, $"{count} pinned: {wide:0} wide");
                }
            foreach (var f in files) File.Delete(f);

            // recent files, arriving and leaving while it's pinned
            using (var bar = new Sidebar(new Settings(Downloads: false, Screenshots: false, Off: others, Folders: [folder])))
            {
                shelfWindow = bar.Window;
                Pin(); Picture("shelf-open00"); Away(); Picture("shelf-pinned00");
                for (int i = 0; i < 4; i++)
                {
                    double before = Width();
                    Make(58 + i, names[i]);
                    for (int f = 0; f < 45; f++) { Thread.Sleep(20); Picture($"shelf-add{i}-{f:00}"); }
                    Thread.Sleep(500);
                    Check(i == 0 || Width() > before + 30, $"{i + 1} recent: {before:0} -> {Width():0}");
                }
                File.Delete(Path.Combine(folder, names[0])); Thread.Sleep(1500); Check(Width() is > 200 and < 250, $"one deleted: {Width():0}");
            }
            using (var bar = new Sidebar(new Settings(Side.Left, Downloads: false, Screenshots: false, Off: others, Folders: [folder])))
            {
                double far = (screen.Right - screen.Left) / screen.Scale - 1;
                Move(far - 1, MidV); Thread.Sleep(150); Move(far - 34, MidV); Thread.Sleep(900); Win.Click(); Away();
                Make(62, names[4]);
                int w = (int)(400 * screen.Scale);
                for (int f = 0; f < 45; f++)
                {
                    Thread.Sleep(20);
                    var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(Win.Picture(screen.Left, screen.Top, w, screen.Bottom - screen.Top)));
                    using var to = File.Create(Path.Combine(outDir, $"look-shelf-left-{f:00}.png")); png.Save(to);
                }
            }

            // a folder that comes later, like a USB stick, next to one that may not be opened
            string late = Path.Combine(folder, "stick"), locked = Path.Combine(folder, "locked");
            Directory.CreateDirectory(locked);
            Process.Start(new ProcessStartInfo("icacls", $"\"{locked}\" /deny \"{Environment.UserName}:(OI)(CI)(RD)\"") { CreateNoWindow = true, RedirectStandardOutput = true })!.WaitForExit();
            try { Directory.GetFiles(locked); throw new InvalidOperationException("The folder isn't locked"); } catch (UnauthorizedAccessException) { }
            using (var bar = new Sidebar(new Settings(Downloads: false, Screenshots: false, Off: others, Folders: [locked, late])))
            {
                Directory.CreateDirectory(late); File.WriteAllText(Path.Combine(late, "on the stick.step"), "x");
                Pin(); Thread.Sleep(800); Away(); Picture("shelf-late");
                File.WriteAllText(Path.Combine(late, "second.step"), "x"); Thread.Sleep(1500); Picture("shelf-late2"); // it's being watched now
                Directory.Delete(late, true); Thread.Sleep(1200); Picture("shelf-late-gone");
                Directory.CreateDirectory(late); File.WriteAllText(Path.Combine(late, "back again.step"), "x");
                Move(1, MidV); Thread.Sleep(1200); Away(); Picture("shelf-late-back");
                Check(!bar.Process.HasExited, "still running after its folder came and went");
                bar.Process.Refresh(); var used = bar.Process.TotalProcessorTime; Thread.Sleep(10_000); bar.Process.Refresh();
                Check((bar.Process.TotalProcessorTime - used).TotalMilliseconds < 100, $"idle with a locked folder: {(bar.Process.TotalProcessorTime - used).TotalMilliseconds} ms in 10 s");
            }
            Process.Start(new ProcessStartInfo("icacls", $"\"{locked}\" /reset") { CreateNoWindow = true, RedirectStandardOutput = true })!.WaitForExit();
        }
        finally { Directory.Delete(folder, true); }
    }
    static nint shelfWindow;

    // ---------- the real app with real data ----------
    // Needs Apple Music open with a song in it, Claude Code running and Codex not. It plays, skips and seeks.
    static void Real()
    {
        var sessions = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().Result;
        var song = sessions.GetSessions().Single(s => s.SourceAppUserModelId.Contains("AppleMusic"));
        if (sessions.GetCurrentSession()?.SourceAppUserModelId != song.SourceAppUserModelId) throw new InvalidOperationException("Another player was used last, the sidebar shows that one. Play and pause Apple Music first");
        bool Playing() => song.GetPlaybackInfo().PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        double At() => song.GetTimelineProperties().Position.TotalSeconds;
        string Title() => song.TryGetMediaPropertiesAsync().AsTask().Result.Title;
        double Row(int i) => ItemV(i) + (i < 2 ? 43 : -43); // five items, Codex isn't there
        void Open(int i) { Move(1, MidV); Thread.Sleep(150); Move(34, Row(i)); Thread.Sleep(1500); }
        void Press(double u, double v, int wait = 900) { Move(u, v); Thread.Sleep(200); Win.Click(); Thread.Sleep(wait); }
        void Film(string name, int count) { for (int i = 0; i < count; i++) { Picture($"{name}{i:00}"); Thread.Sleep(10); } }

        string watched = Directory.CreateTempSubdirectory("smart-sidebar-watched-").FullName;
        try
        {
            using var bar = new Sidebar(new Settings(Downloads: true, Folders: [watched]));
            Thread.Sleep(1500); Picture("real-idle");
            foreach (var item in new[] { ItemId.Music, ItemId.Claude, ItemId.System, ItemId.Shelf, ItemId.Timer }) { Open((int)item); Thread.Sleep(1200); Picture("real-" + item); }

            // music
            Open(0);
            double music = Row(0) - 63 + 47, play = 68 + 211 - 84 - 57; // the bubble's middle, and its play button when the text is short
            Press(play, music + 19, 1500); Check(Playing(), "play"); Picture("real-play");
            double before = At(); Win.Scroll(4); Thread.Sleep(350); Picture("real-scrub"); Thread.Sleep(2500);
            Check(Math.Abs(At() - before - 23) < 3, $"scrolling 4 notches jumps 20 s in Apple Music: {before} -> {At()}");
            Press(play, music + 19, 1500); Check(!Playing(), "pause");
            before = At(); Win.Scroll(4); Thread.Sleep(4000); Picture("real-scrub-paused");
            Press(play, music + 19, 3000); Check(At() - before > 18, $"the same while paused, then playing on: {before} -> {At()}"); Picture("real-scrub-played"); Press(play, music + 19);
            Move(68 + 211 - 47, music); Thread.Sleep(300); Win.Click(); Film("grow", 40); Thread.Sleep(800); Picture("real-big");
            Check(Saved.BigMusic, "the cover makes it big");
            string title = Title(); Press(68 + 276 - 207, music - 47 + 371, 3000); Picture("real-next"); Check(Title() != title, $"next: {title} -> {Title()}");
            Press(68 + 276 - 69, music - 47 + 371, 3000); Picture("real-previous"); Console.WriteLine($"      previous: {Title()}");
            Press(68 + 276 - 138, music - 47 + 371, 4000); Picture("real-length"); Press(68 + 276 - 138, music - 47 + 371);
            Move(68 + 276 - 100, music - 47 + 138); Thread.Sleep(300); Win.Click(); Film("shrink", 40);
            Away(); Move(1, MidV); Thread.Sleep(150); Move(34, Row(0)); Film("open", 30); Move(900, MidV); Film("close", 30);

            // a file lands
            Away();
            string landed = Path.Combine(watched, "new part.step");
            File.WriteAllText(landed + ".crdownload", "x"); Thread.Sleep(900); Picture("real-unfinished");
            File.Move(landed + ".crdownload", landed); Thread.Sleep(650); Film("gulp", 12);
            Open((int)ItemId.Shelf); Picture("real-landed");
            Away();

            // the hook
            using (var pipe = new System.IO.Pipes.NamedPipeClientStream(".", HookPipe.Name, System.IO.Pipes.PipeDirection.Out))
            {
                pipe.Connect(2000);
                int claude = int.Parse(Environment.GetEnvironmentVariable("CLAUDE_PID")!);
                pipe.Write(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { @event = "Stop", cwd = Environment.CurrentDirectory, pid = claude }));
            }
            Thread.Sleep(1500); Picture("real-done");
            Open(1); Picture("real-message");
            Away();
        }
        finally { Directory.Delete(watched, true); }
    }

    // Kills Apple Music while the sidebar is seeking in it. Needs it playing. Argument: its process id, only ever one that was started for this.
    static void MusicDies()
    {
        var music = Process.GetProcessById(int.Parse(Environment.GetEnvironmentVariable("MUSIC_PID")!));
        ItemId[] others = [.. Enum.GetValues<ItemId>().Where(i => i != ItemId.Music)];
        using var bar = new Sidebar(new Settings(Off: others));
        Thread.Sleep(1500);
        Move(1, MidV); Thread.Sleep(150); Move(34, MidV); Thread.Sleep(900); Win.Click(); Thread.Sleep(300); Picture("dies-playing");
        bool dead = false;
        var killer = new Thread(() => { Thread.Sleep(2000); music.Kill(); dead = true; });
        killer.Start();
        for (var clock = Stopwatch.StartNew(); clock.Elapsed.TotalSeconds < 6; Thread.Sleep(5)) Win.Scroll(clock.ElapsedMilliseconds / 500 % 2 == 0 ? 1 : -1);
        Thread.Sleep(1500); Picture("dies-dead");
        Check(dead && !bar.Process.HasExited, "Apple Music was killed in the middle of seeking, the sidebar is still there");
        Away();
    }

    // The wheel set to volume changes Apple Music's own volume in the mixer. Needs it playing.
    static void Volume()
    {
        const string plays = "AMPLibraryAgent";
        double was = MixerVolume.Get(plays) ?? throw new InvalidOperationException("Apple Music isn't playing");
        try
        {
            MixerVolume.Set(plays, 0.5);
            ItemId[] others = [.. Enum.GetValues<ItemId>().Where(i => i != ItemId.Music)];
            using var bar = new Sidebar(new Settings(Off: others, MusicWheel: MusicWheel.Volume));
            Thread.Sleep(1500);
            double at = 0;
            Move(1, MidV); Thread.Sleep(150); Move(34, MidV); Thread.Sleep(900);
            Win.Scroll(-4); Thread.Sleep(600); Picture("volume-down"); at = MixerVolume.Get(plays)!.Value;
            Check(Math.Abs(at - 0.42) < 0.005, $"4 notches down: 0.5 -> {at:0.000}");
            Win.Scroll(2); Thread.Sleep(600); at = MixerVolume.Get(plays)!.Value;
            Check(Math.Abs(at - 0.46) < 0.005, $"2 notches up: {at:0.000}");
            for (int i = 0; i < 40; i++) { Win.Scroll(1); Thread.Sleep(5); }
            Thread.Sleep(800); Picture("volume-full"); at = MixerVolume.Get(plays)!.Value;
            Check(at == 1, $"fast scrolling adds up and stops at full: {at:0.000}");
            Away();
        }
        finally { MixerVolume.Set(plays, was); }
    }

    static void Hook(string name, string folder, int process)
    {
        using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", HookPipe.Name, System.IO.Pipes.PipeDirection.Out);
        pipe.Connect(2000);
        pipe.Write(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new { @event = name, cwd = folder, pid = process }));
    }

    // The rest of the real app. Needs Claude Code running in VS Code.
    static void Finish()
    {
        const string run = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run";
        double Row(int i) => ItemV(i) + (i < 2 ? 43 : -43);
        double gear = ItemV(5) - 43 + 63 + 34, panel = MidV - Motion.SettingsSize.H / 2;
        double R(double x) => 340 - x;
        void Press(double u, double v, int wait = 900) { Move(u, v); Thread.Sleep(200); Win.Click(); Thread.Sleep(wait); }
        string Started() => (string?)Microsoft.Win32.Registry.GetValue(run, "SmartSidebar", null) ?? "";
        int claude = int.Parse(Environment.GetEnvironmentVariable("CLAUDE_PID")!);
        Guid desktop = Win.CurrentDesktop;
        string project = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "nowhere", "Smart Sidebar", "src"));

        string file = Path.Combine(outDir, "settings.json");
        File.WriteAllText(file, "{\"side\": \"rig");
        var process = Process.Start(exe, ["--settings", file]);
        nint window = Win.WindowOf(process, "Smart Sidebar");
        Thread.Sleep(2500);

        OpenAt(3); Press(Motion.GearU, gear); Picture("finish-damaged");
        Check(File.Exists(Path.Combine(outDir, "settings.damaged.json")), "the damaged settings file was kept");
        if (Started() != "") throw new InvalidOperationException("It already starts with Windows, not touching that");
        Press(R(300), panel + 371); Picture("finish-startup");
        Check(Started() == $"\"{exe}\"", $"start with Windows: {Started()}");
        const string approved = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        Microsoft.Win32.Registry.SetValue(approved, "SmartSidebar", new byte[] { 3, 0, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8 }); // what Task Manager writes
        Press(R(302), panel + 36); OpenAt(3); Press(Motion.GearU, gear); Picture("finish-startup-off");
        Press(R(300), panel + 371); Picture("finish-startup-on");
        Check(Started() != "" && Microsoft.Win32.Registry.GetValue(approved, "SmartSidebar", null) == null, "turned off in Task Manager, then on again here");
        Press(R(300), panel + 371); Check(Started() == "", "and off again");

        Press(R(87), panel + 36); Move(R(100), panel + 300); Win.Scroll(-10); Thread.Sleep(600); Picture("finish-items");
        Press(R(60), panel + 68 + 324 - 16, 2500);
        nint dialog = Win.GetForegroundWindow(); Picture("finish-folder");
        Win.GetWindowText(dialog, out string title); Check(title == "Show new files from this folder", $"the folder picker is in front: {title}");
        Win.Chord(0x1B); Thread.Sleep(800);
        Press(R(302), panel + 36); Away();

        // Open goes to this session's window
        Hook("Notification", @"C:\a folder with quite a long name for a project", claude); Thread.Sleep(1500); Picture("finish-ask");
        OpenAt(1); Move(34, Row(1)); Thread.Sleep(1200); Picture("finish-long");
        Hook("Stop", project, claude); Thread.Sleep(1200); Picture("finish-newer");
        Press(68 + 16 + 33, Row(1) + 15, 2000);
        nint code = Win.GetForegroundWindow(); Win.GetWindowText(code, out title);
        Check(title.Contains("Smart Sidebar") && title.EndsWith("Visual Studio Code"), $"Open went to: {title}");
        Win.SwitchTo(desktop); Win.SetForegroundWindow(backdrop.Handle); Away(); Picture("finish-opened");

        // and so does going there without it
        Hook("Stop", project, claude); Thread.Sleep(1500); Picture("finish-waiting");
        Win.SetForegroundWindow(code); Thread.Sleep(1800); Win.SwitchTo(desktop); Thread.Sleep(500); Picture("finish-seen");

        // with its window already in front it stays until something is done there, moving the mouse isn't enough
        Win.SetForegroundWindow(code); Thread.Sleep(1200); Hook("Stop", project, claude); Thread.Sleep(1500); Picture("finish-front");
        Glide(700, MidV + 100, 1); Thread.Sleep(3000); Glide(900, MidV, 1); Thread.Sleep(500); Picture("finish-front-moved");
        Win.Scroll(-1); Thread.Sleep(900); Picture("finish-front-scrolled-elsewhere");
        var place = Native.AllScreens().Select(s => new Native.Point { X = (s.Left + s.Right) / 2, Y = (s.Top + s.Bottom) / 2 }).First(m => Native.WindowUnder(m) == code);
        Win.MoveTo(place.X, place.Y); Thread.Sleep(500); Win.Scroll(-1); Thread.Sleep(900); Picture("finish-front-scrolled");
        Move(900, MidV); Hook("Stop", project, claude); Thread.Sleep(4000); Picture("finish-front-again"); Win.Chord(0x10); Thread.Sleep(900); Picture("finish-front-typed"); // Shift by itself does nothing in there
        Hook("Stop", project, claude); Thread.Sleep(1500); OpenAt(1); Move(34, Row(1)); Thread.Sleep(900); Picture("finish-front-hovered"); Away(); Picture("finish-front-left");
        Win.SwitchTo(desktop); Win.SetForegroundWindow(backdrop.Handle); Thread.Sleep(500);

        // a window that's closed instead
        var other = Process.Start("charmap.exe"); Win.WindowOf(other, "Character Map"); Win.SetForegroundWindow(backdrop.Handle); Thread.Sleep(500);
        Hook("Notification", @"C:\code\gone", other.Id); Thread.Sleep(1500); Picture("finish-other");
        other.CloseMainWindow(); Thread.Sleep(4500); Picture("finish-other-closed");

        OpenAt(3); Press(Motion.GearU, gear); Press(R(36), panel + 398 + 10, 100);
        Check(process.WaitForExit(5000) && process.ExitCode == 0, "Quit ends it");
    }

    // ---------- look ----------
    static void Look()
    {
        void Shot(string name)
        {
            Win.CheckAlone();
            int w = (int)(400 * screen.Scale);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(Win.Picture(screen.Right - w, screen.Top, w, screen.Bottom - screen.Top)));
            using var file = File.Create(Path.Combine(outDir, $"look-{name}.png"));
            png.Save(file);
        }
        void Press(double u, double v, int wait = 1500) { Move(u, v); Thread.Sleep(200); Win.Click(); Thread.Sleep(wait); }
        double top = ItemV(0) - 63, gear = ItemV(5) + 63 + 34, settings = MidV - Motion.SettingsSize.H / 2; // the strip's top, the gear, the top of the settings
        string[] names = ["music", "claude", "codex", "system", "shelf", "timer"];
        using (var bar = new Sidebar("--still", "on"))
        {
            Shot("idle");
            for (int i = 0; i < 6; i++) { OpenAt(i); Shot(names[i]); }
            Press(Motion.GearU, gear); Move(170, settings + 300); Thread.Sleep(600); Shot("settings");
            Press(340 - 80, settings + 36); Move(170, settings + 410); Thread.Sleep(600); Shot("settings-items");
            Press(84, settings + 68 + 16); Move(170, settings + 410); Thread.Sleep(600); Shot("settings-music"); // the arrow on Music's row
            Press(300, settings + 36); Press(84, settings + 68 + 16 + 4 * 32, 60); Shot("settings-shelf-sliding"); // back, then Shelf's arrow: the second item page slides in too
            Move(170, settings + 410); Thread.Sleep(600); Shot("settings-shelf");
            Press(300, settings + 36); Press(340 - 140, settings + 36); Move(170, settings + 410); Thread.Sleep(600); Shot("settings-general");
            Press(38, settings + 36); Away(); Shot("closed-again");
            OpenAt(3); Press(34, ItemV(3)); Away(); Shot("pinned");
            OpenAt(0); Press(230, top + 47); Shot("music-big");
            Press(68 + 276 - 100, top + 200); Shot("music-small-again");
        }
        foreach (var (name, steps, item) in new (string, string, int?)[] { ("done", "0.1:0", null), ("ask", "0.1:1", null), ("out", "0.1:4", null), ("claude-message", "0.1:0", 1) })
            using (var bar = new Sidebar("--still", "on", "--do", steps))
            {
                if (item is { } i) OpenAt(i); else Thread.Sleep(1200);
                Shot(name);
                Away();
            }
        Console.WriteLine("saved pictures");
    }
}
