using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SmartSidebar;

namespace WindowTest;

/// <summary>The real sidebar with the mockup's pretend data, and a panel to set things off.</summary>
static class Bench
{
    static double Seconds() => Stopwatch.GetElapsedTime(0).TotalSeconds;
    static Brush B(int hex) => Ui.Solid(hex);

    static BitmapSource Draw(Action<DrawingContext> paint)
    {
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen()) { dc.PushTransform(new ScaleTransform(2.5, 2.5)); paint(dc); dc.Pop(); }
        var picture = new RenderTargetBitmap(500, 500, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        picture.Freeze();
        return picture;
    }
    static void Lines(DrawingContext dc, string path, int color, double width) => dc.DrawGeometry(null, new Pen(B(color), width), Geometry.Parse(path));

    static readonly Track[] Tracks =
    [
        new("Low Tide Radio", "Marrow Lane", 214, Draw(dc =>
        {
            dc.DrawRectangle(B(0xf2a65a), null, new(0, 0, 200, 200)); dc.DrawEllipse(B(0xe4432f), null, new(118, 92), 50, 50);
            dc.DrawRectangle(B(0x20303f), null, new(0, 118, 200, 82)); Lines(dc, "M62 132h112M76 146h84M54 160h104M90 174h60", 0xf2a65a, 5);
        }), Ui.Rgb(0xff8a4c)),
        new("Fog Signal", "Ida Quill", 187, Draw(dc =>
        {
            dc.DrawRectangle(B(0xdfe7ee), null, new(0, 0, 200, 200));
            foreach (var (r, c) in new[] { (150, 0xb3cbe6), (122, 0x7fa6d6), (94, 0x4a78b8), (66, 0x264f8f), (38, 0x0f2a57) }) dc.DrawEllipse(B(c), null, new(30, 180), r, r);
        }), Ui.Rgb(0x7fb2ff)),
        new("Copper Wire With a Very Long Title", "The Understudies", 251, Draw(dc =>
        {
            dc.DrawRectangle(B(0x173a2f), null, new(0, 0, 200, 200));
            for (int i = 0; i < 7; i++) Lines(dc, $"M{-20 + i * 34} 210C{10 + i * 34} 120 {-40 + i * 38} 90 {20 + i * 30} -10", i % 2 == 1 ? 0xe7c24b : 0xd9683c, 9);
        }), Ui.Rgb(0xe7c24b)),
    ];

    static ShelfFile Fake(string name, ImageSource? picture = null) => new(Path.Combine(Path.GetTempPath(), name), name, Files.Label(name), Files.Color(name), picture);

    public static int Run(string[] args)
    {
        string? Option(string name) { int i = Array.IndexOf(args, name); return i >= 0 ? args[i + 1] : null; }
        var app = new Application();
        var settings = Option("--settings") is { } file ? Settings.Load(file, out _) : new();
        var player = new Player(Seconds) { Track = Tracks[0], Position = 71, Playing = true };
        double clockSkip = 0;
        var timer = new Countdown(() => Seconds() + clockSkip);
        var bar = new SidebarWindow(settings, player, timer, Option("--frames"));
        if (Option("--settings") is { } save) bar.SettingsChanged += s => s.Save(save);
        int track = 0, parts = 4;

        // music
        void Skip(int n) { track = (track + n + Tracks.Length) % Tracks.Length; (player.Track, player.Position) = (Tracks[track], 0); bar.ShowMusic(); }
        bar.View.Music.Skip += Skip;
        bar.View.Music.PlayPause += () => { player.Playing = !player.Playing; bar.ShowMusic(); };
        bar.ShowMusic();

        // Claude and Codex
        double now = 62, week = 41;
        Usage claude() => new(now, week, "2h 14m left");
        void Claude(double n, double w)
        {
            bool high = now < 90 && n >= 90, all = now < 100 && n >= 100;
            (now, week) = (n, w);
            bar.ShowUsage(ItemId.Claude, claude());
            if (all) bar.Raise(Alert.Out); else if (high) bar.Raise(Alert.High); else if (n < 90) bar.ClearUsageAlert();
        }
        bar.ShowUsage(ItemId.Claude, claude());
        bar.ShowUsage(ItemId.Codex, new(21, 12, "2h 14m left"));
        bar.View.Claude.Open += () =>
        {
            bar.ClearClaude();
            if (Option("--open") is not { } window) return;
            Native.SetForegroundWindow((nint)long.Parse(window));
            bar.Tell(Alert.Ask, "Wants to run a command"); // and again for the next desktop
        };
        if (Option("--open") != null) bar.Tell(Alert.Ask, "Wants to run a command");

        // system
        var dice = new Random(1);
        double cpu = 12, ram = 47, gpu = 34;
        var load = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        load.Tick += (_, _) =>
        {
            gpu = Math.Clamp(gpu + (dice.NextDouble() - 0.48) * 16, 8, 96); cpu = Math.Clamp(cpu + (dice.NextDouble() - 0.5) * 9, 3, 70); ram = Math.Clamp(ram + (dice.NextDouble() - 0.5) * 1.5, 30, 80);
            bar.ShowLoad(cpu, ram, gpu);
        };
        bar.Watched += on => load.IsEnabled = on && Option("--still") == null;
        bar.ShowLoad(cpu, ram, gpu);

        // shelf
        var screenshot = Draw(dc =>
        {
            dc.DrawRectangle(B(0x26323d), null, new(0, 0, 200, 200)); dc.DrawRoundedRectangle(B(0xf5f7f9), null, new(22, 34, 156, 104), 8, 8);
            Lines(dc, "M38 60h90M38 80h120M38 100h70", 0xa9b4bf, 8);
        });
        List<ShelfFile> recent = [Fake("Screenshot 141.png", screenshot), Fake("Unit 5 FRQ.pdf"), Fake("hinge v4.step"), Fake("logs.zip")], kept = [];
        void ShowShelf() { bar.Change(bar.Settings with { Shelf = [.. kept.Select(f => f.Path)] }); bar.ShowShelf(kept.Count > 0 ? kept : recent, kept.Count); }
        ShowShelf();
        bar.FilesDropped += paths => { foreach (string p in paths) kept.Insert(0, new(p, Path.GetFileName(p), Files.Label(p), Files.Color(p), null)); ShowShelf(); };
        bar.FileTaken += f => { kept.Remove(f); ShowShelf(); };
        bar.View.Shelf.Clear += () => { kept.Clear(); ShowShelf(); };
        bar.View.Settings.Quit += app.Shutdown;

        (string, Action)[] actions =
        [
            ("Claude finishes", () => bar.Tell(Alert.Done, "Finished in Isotone")),
            ("Claude asks permission", () => bar.Tell(Alert.Ask, "Wants to run a command")),
            ("You go to Claude", () => bar.ClearClaude()),
            ("Claude hits 94%", () => { Claude(62, 41); Claude(94, 47); }),
            ("Claude runs out", () => { Claude(62, 41); Claude(100, 48); }),
            ("Claude limit resets", () => Claude(0, 48)),
            ("Claude closes", () => bar.ShowUsage(ItemId.Claude, null)),
            ("Claude starts", () => bar.ShowUsage(ItemId.Claude, claude())),
            ("Timer ends in 3 s", () => { timer.Choose(60); timer.Toggle(); clockSkip += 57; bar.View.Timer.Nudge(); }),
            ("Next track", () => Skip(1)),
            ("Download lands", () => { recent.Insert(0, Fake($"part {++parts}.step")); ShowShelf(); bar.DownloadLanded(); }),
        ];
        if (Option("--do") is { } steps) // "0.5:4,2:1" does action 4 after 0.5 s and action 1 after 2 s
            foreach (string step in steps.Split(','))
            {
                var at = new DispatcherTimer { Interval = TimeSpan.FromSeconds(double.Parse(step.Split(':')[0], System.Globalization.CultureInfo.InvariantCulture)) };
                at.Tick += (_, _) => { at.Stop(); actions[int.Parse(step.Split(':')[1])].Item2(); };
                at.Start();
            }
        if (Option("--panel") != null)
        {
            var list = new StackPanel { Margin = new(16) };
            foreach (var (name, act) in actions)
            {
                var button = new Button { Content = name, Padding = new(12, 6, 12, 6), Margin = new(0, 0, 0, 6) };
                button.Click += (_, _) => act();
                list.Children.Add(button);
            }
            var panel = new Window { Title = "Smart Sidebar test panel", Content = list, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterScreen, ResizeMode = ResizeMode.NoResize, ShowActivated = false };
            panel.Closed += (_, _) => app.Shutdown();
            panel.Show();
        }
        return app.Run(bar);
    }
}
