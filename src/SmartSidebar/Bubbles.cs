using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmartSidebar;

/// <summary>The contents of a bubble, of the settings or of the drop pocket. Fades in once its bubble is big enough.</summary>
abstract class Panel : Canvas
{
    const double FadeIn = 0.2, FadeInDelay = 0.09, FadeOut = 0.09;
    readonly TranslateTransform place = new();
    double shown, waited;

    protected Panel() { RenderTransform = place; Opacity = 0; Visibility = Visibility.Hidden; }

    public abstract ItemSize Box { get; }
    public bool On { get; private set; }
    protected virtual void Turned() { }

    /// <param name="under">How far it has slid under the strip's icons. It's gone before it gets there.</param>
    /// <returns>Still fading.</returns>
    public bool Show(bool on, double x, double y, double under, double seconds)
    {
        if (on != On) { On = on; waited = 0; Turned(); }
        if (under > 1) shown = on ? 1 : 0;
        else if (!on) shown = Math.Max(0, shown - seconds / FadeOut);
        else if ((waited += seconds) > FadeInDelay) shown = Math.Min(1, shown + seconds / FadeIn);
        double opacity = shown * shown * (3 - 2 * shown) * (under > 1 ? Math.Clamp(1 - under / 45, 0, 1) : 1);
        if (Opacity != opacity) Opacity = opacity;
        var visible = opacity > 0 ? Visibility.Visible : Visibility.Hidden;
        if (Visibility != visible) Visibility = visible;
        IsHitTestVisible = on;
        if (visible == Visibility.Visible) (place.X, place.Y) = (x, y);
        return shown != (on ? 1 : 0);
    }

    protected T Add<T>(T e, double x, double y) where T : UIElement { Children.Add(e.At(x, y)); return e; }

    protected static TextBlock Title(string text = "") => Ui.Text(13.5, 17, Ui.Medium, Ui.Ink, text);
    protected static TextBlock Small(string text = "") => Ui.Text(11.5, 14, Ui.Regular, Ui.Dim, text);

    /// <summary>A big number over a small label.</summary>
    protected Rolling Column(int index, string label)
    {
        var number = Add(new Rolling(21), 20 + 70 * index, 39);
        Add(Small(label), 20 + 70 * index, 65.1);
        return number;
    }
}

sealed class MusicPanel : Panel
{
    const double Scrub = 5; // seconds per wheel notch
    readonly Player player;
    readonly Picture cover = new() { Cursor = Cursors.Hand };
    readonly TextBlock song = Title(), by = Small().Tabular(), now = Small().Tabular(), end = Small().Tabular();
    readonly Canvas controls = new(), progress = new();
    readonly Meter line = new(), scrub = new() { Height = 5, Opacity = 0, IsHitTestVisible = false };
    readonly Border lineHit = new() { Background = Brushes.Transparent, Height = 14, Width = 236, Cursor = Cursors.Hand };
    readonly Icon playIcon = new("play", 18);
    readonly Tap previous, play, next;
    readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(200) };
    double column = 100, size, scrubUntil = double.MinValue;
    bool big;

    public event Action? PlayPause, BigClicked;
    public event Action<int>? Skip;
    public event Action<double>? Seek;
    /// <summary>Wheel notches, when the wheel is for the volume.</summary>
    public event Action<double>? Volume;
    public MusicWheel WheelDoes;
    double? volume; // the player's, as last seen

    public MusicPanel(Player player)
    {
        this.player = player;
        previous = Button("prev", "Previous", () => Skip?.Invoke(-1));
        play = Button(playIcon, "Play or pause", () => PlayPause?.Invoke());
        next = Button("next", "Next", () => Skip?.Invoke(1));
        controls.Children.Add(previous); controls.Children.Add(play); controls.Children.Add(next);
        controls.Height = 32;
        lineHit.Child = line; line.Height = 5; line.VerticalAlignment = VerticalAlignment.Center;
        progress.Size(236, 32);
        progress.Children.Add(lineHit);
        progress.Children.Add(now.At(0, 18));
        Canvas.SetRight(end, 0); Canvas.SetTop(end, 18);
        progress.Children.Add(end);
        Add(cover, 17, 17); Add(song, 0, 0); Add(by, 0, 0); Add(progress, 20, 314); Add(controls, 0, 0); Add(scrub, 91, 64);

        cover.Named("Switch size");
        cover.MouseLeftButtonUp += (_, _) => BigClicked?.Invoke();
        lineHit.MouseEnter += (_, _) => Ui.Animate(line, HeightProperty, 8, 0.2, Ui.Ease);
        lineHit.MouseLeave += (_, _) => Ui.Animate(line, HeightProperty, 5, 0.2, Ui.Ease);
        lineHit.MouseLeftButtonUp += (_, e) => JumpTo(e.GetPosition(lineHit).X / lineHit.Width * (player.Track?.Length ?? 0));
        tick.Tick += (_, _) => ShowPosition();
        Refresh();
    }

    static Tap Button(string icon, string name, Action click) => Button(new Icon(icon, 18), name, click);
    static Tap Button(Icon icon, string name, Action click)
    {
        var b = new Tap(icon, Colors.Transparent, Color.FromArgb(0x1c, 255, 255, 255), 0.84).Named(name); // Lay sizes it
        b.Click += click;
        return b;
    }

    public bool Big { get => big; set { big = value; Turned(); } }
    public override ItemSize Box => big ? new(276, 402) : new(111 + column, 94);

    /// <summary>The track, or whether it's playing, changed.</summary>
    public void Refresh()
    {
        var t = player.Track;
        song.Text = t?.Title ?? "";
        end.Text = t?.Length > 0 ? Ui.Clock(t.Length) : "";
        cover.Image = t?.Cover;
        line.Accent = scrub.Accent = Ui.Solid(t?.Accent ?? Colors.White);
        column = t == null ? 100 : Math.Clamp(Math.Max(Ui.Width(t.Title, 13.5, Ui.Medium), Ui.Width(t.Artist, 11.5, Ui.Regular)), 100, 170); // the small bubble is as wide as its text
        playIcon.Shown = player.Playing ? "pause" : "play";
        scrub.Width = column;
        lineHit.IsHitTestVisible = player.Seekable;
        Dim(previous, player.Can.Previous); Dim(next, player.Can.Next);
        Lay();
        ShowPosition();
        Turned();
    }

    static void Dim(Tap button, bool works) => (button.Opacity, button.IsHitTestVisible) = (works ? 1 : 0.3, works);

    /// <summary>How big it really is right now: 0 small, 1 big.</summary>
    public void Grow(double m)
    {
        if (m == size) return;
        size = m;
        Lay();
    }

    void Lay()
    {
        double m = size;
        cover.Size(60 + 182 * m, 60 + 182 * m);
        cover.Radius = 19 + 5 * m;
        // the two layouts trade places while nothing of them shows, so text never crosses the cover
        double swap = m < 0.5 ? Math.Clamp(1 - m / 0.12, 0, 1) : Math.Clamp((m - 0.7) / 0.3, 0, 1);
        bool wide = m >= 0.5;
        (song.Opacity, by.Opacity) = (swap, swap);
        (song.Width, by.Width) = wide ? (236, 236) : (column, column);
        song.FontSize = wide ? 15 : 13.5;
        if (wide) { song.At(20, 271); by.At(20, 291); controls.At(48, 348); } else { song.At(91, 15); by.At(91, 33); controls.At(84, 50); }
        controls.Width = wide ? 180 : column + 14;
        double side = wide ? 42 : 32, middle = wide ? 46 : 32, down = (middle - side) / 2, icon = wide ? 29 : 18;
        Fit(previous, side, icon); Fit(play, middle, wide ? 34 : 18); Fit(next, side, icon);
        previous.At(0, down); play.At((controls.Width - middle) / 2, 0); next.At(controls.Width - side, down);
        progress.Opacity = wide ? swap : 0;
        progress.IsHitTestVisible = wide;
        controls.Opacity = Overlay ? 0 : swap;
    }

    static void Fit(Tap button, double size, double icon)
    {
        button.Size(size, size).CornerRadius = new(size / 2);
        ((Icon)button.Child).Size(icon, icon);
    }

    static double Now => Environment.TickCount64 / 1000.0;
    bool Scrubbing => Now < scrubUntil;
    /// <summary>The small player shows where it scrubs to, or the volume, in place of its buttons.</summary>
    bool Overlay => Scrubbing && size < 0.5 && (WheelDoes != MusicWheel.Volume || volume != null);

    protected override void Turned()
    {
        tick.IsEnabled = On && (Scrubbing || player.Playing);
        if (On) ShowPosition();
    }

    void ShowPosition()
    {
        double at = player.Position, length = player.Track?.Length ?? 0, part = length > 0 ? at / length : 0;
        bool loud = WheelDoes == MusicWheel.Volume, overlay = Overlay;
        line.Part = part;
        scrub.Part = loud && volume is { } v ? v : part;
        now.Text = Ui.Clock(at);
        by.Text = Scrubbing && loud && volume is { } shown ? FormattableString.Invariant($"Volume {Math.Round(shown * 100)}%")
            : overlay ? $"{Ui.Clock(at)} / {Ui.Clock(length)}" : player.Track?.Artist ?? "";
        if (controls.IsHitTestVisible == overlay)
        {
            controls.IsHitTestVisible = !overlay;
            controls.Opacity = overlay ? 0 : 1;
            Ui.Animate(scrub, OpacityProperty, overlay ? 1 : 0, 0.2, Ui.Ease);
        }
        if (!Scrubbing && !player.Playing) tick.IsEnabled = false;
    }

    void JumpTo(double seconds)
    {
        if (!player.Seekable) return;
        player.SeekTo(seconds);
        ShowPosition();
        Seek?.Invoke(player.Position);
    }

    public void Wheel(double notches)
    {
        if (WheelDoes == MusicWheel.Scrub && !player.Seekable) return; // the volume works on radio too
        if (!Scrubbing) volume = null; // it may have been changed elsewhere since: wait for a fresh reading
        scrubUntil = Now + 0.9;
        if (WheelDoes == MusicWheel.Volume) Volume?.Invoke(notches);
        else JumpTo(player.Position + notches * Scrub);
        Turned();
    }

    /// <summary>The player's volume after a turn of the wheel, 0 to 1. Null when it couldn't be changed.</summary>
    public void ShowVolume(double? to) { volume = to; ShowPosition(); }
}

/// <param name="Now">Percent of the 5-hour limit, null when it isn't known.</param>
/// <param name="Week">Percent of the weekly limit.</param>
/// <param name="Note">Time left, or how old the numbers are.</param>
sealed record Usage(double? Now, double? Week, string Note);

sealed class UsagePanel : Panel
{
    readonly string name;
    readonly Rolling now, week;
    readonly StackPanel head = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock title = Title(), note = Small();
    readonly Border dot = new() { Width = 8, Height = 8, CornerRadius = new(4), Margin = new(0, 0, 8, 0), Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
    readonly Tap open = new(Ui.Text(13, 16, Ui.Medium, Brushes.Black, "Open"), Ui.Rgb(0xf4f5f7), pressed: 0.92) { CornerRadius = new(16), Padding = new(17, 0, 17, 0), Height = 32 };
    bool message;
    ItemSize box = new(160, 94);

    public event Action? Open;

    public UsagePanel(string name)
    {
        title.Text = this.name = name;
        title.MaxWidth = 210; // a long folder name ends in dots
        note.Margin = new(7, 2, 0, 0);
        head.Children.Add(dot); head.Children.Add(title); head.Children.Add(note);
        Add(head, 20, 15);
        now = Column(0, "5-hour"); week = Column(1, "Weekly");
        SetRight(open, 16); SetTop(open, 45);
        Children.Add(open);
        Height = box.H;
        open.Click += () => Open?.Invoke();
        Message(null, default);
    }

    public override ItemSize Box => box;

    // With a message, just wide enough for it and for Open next to the numbers.
    void Fit()
    {
        static double Wide(UIElement e) { e.Measure(new(double.PositiveInfinity, double.PositiveInfinity)); return e.DesiredSize.Width; }
        box = box with { W = message ? Math.Ceiling(Math.Max(20 + Wide(head), 90 + Math.Max(Wide(week), Ui.Width("Weekly", 11.5, Ui.Regular)) + 20 + Wide(open)) + 16) : 160 };
        if (message) Width = box.W; // afterwards Open stays where it is while it fades
    }

    public void Show(Usage u)
    {
        now.Show(Percent(u.Now)); week.Show(Percent(u.Week));
        note.Text = u.Note;
        Fit();
    }

    public static string Percent(double? p) => p is { } x ? FormattableString.Invariant($"{Math.Floor(x)}%") : "-";

    /// <summary>Claude finished or wants something.</summary>
    public void Message(string? text, Color color)
    {
        message = text != null;
        title.Text = text ?? name;
        dot.Background = Ui.Solid(color);
        dot.Visibility = message ? Visibility.Visible : Visibility.Collapsed;
        note.Visibility = message ? Visibility.Collapsed : Visibility.Visible;
        open.IsHitTestVisible = message;
        Ui.Animate(open, OpacityProperty, message ? 1 : 0, 0.2, Ui.Ease);
        Fit();
    }
}

sealed class SystemPanel : Panel
{
    readonly Rolling cpu, ram, gpu;
    public SystemPanel()
    {
        Add(Title("System"), 20, 15);
        (cpu, ram, gpu) = (Column(0, "CPU"), Column(1, "RAM"), Column(2, "GPU"));
    }
    public override ItemSize Box => new(232, 94);
    public void Show(double cpu, double ram, double? gpu)
    {
        foreach (var (number, value) in new (Rolling, double?)[] { (this.cpu, cpu), (this.ram, ram), (this.gpu, gpu) }) number.Show(value is { } v ? $"{Math.Round(v)}%" : "-");
    }
}

sealed class TimerPanel : Panel
{
    readonly Countdown timer;
    readonly Rolling clock;
    readonly TextBlock note = Small();
    readonly Icon goIcon = new("play", 16, brush: Brushes.Black);
    readonly Tap minus, plus, reset, go;
    public event Action? Changed;

    public TimerPanel(Countdown timer)
    {
        this.timer = timer;
        var title = Title("Timer");
        var head = new StackPanel { Orientation = Orientation.Horizontal, Children = { title, note } };
        note.Margin = new(7, 2, 0, 0);
        Add(head, 20, 15);
        clock = Add(new Rolling(30), 20, 42);
        minus = Button(new Icon("minus", 16, 2), "Less time", 132, timer.Minus);
        plus = Button(new Icon("plus", 16, 2), "More time", 172, timer.Plus);
        reset = Button(new Icon("reset", 16, 2), "Reset", 172, timer.Reset);
        go = Button(goIcon, "Start or pause", 212, timer.Toggle, Ui.TimerBlue);
        Refresh();
    }

    public override ItemSize Box => new(262, 94);
    /// <summary>The timer was changed from outside.</summary>
    public void Nudge() => Changed?.Invoke();

    Tap Button(Icon icon, string name, double x, Action click, Color? color = null)
    {
        var b = Add(new Tap(icon, color ?? Ui.Rgb(0x232427), color ?? Ui.Rgb(0x323438)) { CornerRadius = new(17) }.Size(34, 34).Named(name), x, 44);
        b.Click += () => { click(); Changed?.Invoke(); };
        return b;
    }

    public void Refresh()
    {
        bool active = timer.Active;
        clock.Show(ClockText);
        goIcon.Shown = timer.Running ? "pause" : "play";
        note.Text = timer.Running ? $"ends {DateTime.Now.AddSeconds(timer.Left):t}" : active ? "paused" : "";
        reset.Visibility = active ? Visibility.Visible : Visibility.Hidden;
        minus.Visibility = plus.Visibility = active ? Visibility.Hidden : Visibility.Visible;
    }

    string ClockText { get { string t = Ui.Clock(Math.Ceiling(timer.Left)); return t.Length < 5 ? "0" + t : t; } }
}

/// <summary>Opens out of the bar when a file touches it.</summary>
sealed class PocketPanel : Panel
{
    readonly Border slot = new() { Width = 66, Height = 66, CornerRadius = new(24), BorderThickness = new(4), BorderBrush = Ui.Track, RenderTransformOrigin = new(0.5, 0.5), RenderTransform = new ScaleTransform(0.5, 0.5) };
    readonly TextBlock label = Ui.Text(11.5, 14, Ui.Medium, Ui.Ink, "Drop to keep");

    public PocketPanel()
    {
        Add(slot, 29, 20);
        label.TextAlignment = TextAlignment.Center; label.Width = 124;
        Add(label, 0, 94);
    }

    public override ItemSize Box => Motion.PocketSize;

    protected override void Turned()
    {
        if (On) label.Text = "Drop to keep";
        Ui.Scale((ScaleTransform)slot.RenderTransform, On ? 1 : 0.5, 0.4, Ui.Pop);
    }

    /// <summary>The file flies from the mouse into the slot, then into the edge.</summary>
    /// <param name="away">Toward the edge: 1 = right, -1 = left.</param>
    public async void Swallow(FrameworkElement tile, Point from, int away, string text)
    {
        label.Text = text;
        var move = new TranslateTransform(from.X - 62, from.Y - 53);
        var scale = new ScaleTransform(1.1, 1.1);
        tile.RenderTransformOrigin = new(0.5, 0.5);
        tile.RenderTransform = new TransformGroup { Children = { scale, move } };
        Add(tile, 35, 26);
        var snap = new System.Windows.Media.Animation.KeySpline(0.2, 1.3, 0.4, 1);
        Ui.Animate(move, TranslateTransform.XProperty, 0, 0.3, snap); Ui.Animate(move, TranslateTransform.YProperty, 0, 0.3, snap);
        Ui.Scale(scale, 1, 0.3, snap);
        await Task.Delay(640);
        var pull = new System.Windows.Media.Animation.KeySpline(0.5, 0, 0.9, 0.4);
        Ui.Animate(move, TranslateTransform.XProperty, away * 70, 0.26, pull);
        Ui.Scale(scale, 0.35, 0.26, pull);
        Ui.Animate(tile, OpacityProperty, 0, 0.26, pull);
        await Task.Delay(300);
        Children.Remove(tile);
    }
}

/// <param name="Label">Shown when there is no picture, like PDF.</param>
sealed record ShelfFile(string Path, string Name, string Label, Color Color, ImageSource? Picture)
{
    public static ShelfFile Of(string path, ImageSource? picture = null) => new(path, System.IO.Path.GetFileName(path), Files.Label(path), Files.Color(path), picture);

    public FrameworkElement Tile(double size = 54)
    {
        if (Picture != null) return new Picture { Image = Picture, Radius = size / 3 }.Size(size, size);
        var label = Ui.Text(11.5, 14, FontWeights.SemiBold, Ui.Solid(0x111111), Label);
        (label.HorizontalAlignment, label.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        return new Border { Width = size, Height = size, CornerRadius = new(size / 3), Background = Ui.Solid(Color), Child = label };
    }
}

sealed class ShelfPanel : Panel
{
    readonly TextBlock title = Title();
    readonly Tap clear = new(Ui.Text(13.5, 17, Ui.Regular, Ui.Dim, "Clear"), pressed: 0.95);
    readonly List<Tile> tiles = [];
    string text = "";
    bool dropping, kept;
    ItemSize box;

    public event Action? Clear;
    /// <summary>The user started dragging a file out of the shelf.</summary>
    public event Action<ShelfFile>? DragOut;

    public const int Most = 12;

    public ShelfPanel()
    {
        ClipToBounds = true; // while it grows
        Add(title, 20, 15);
        SetRight(clear, 20); SetTop(clear, 15);
        Children.Add(clear);
        clear.Click += () => Clear?.Invoke();
        Show([], 0);
    }

    public override ItemSize Box => box;

    /// <summary>As big as the files in it, but wide enough for the line above them.</summary>
    public static ItemSize Fit(int files, double line)
    {
        if (files == 0) return new(40 + line, 47);
        return new(Math.Max(32 + 66 * Columns(files), 40 + line), 44 + 82 * Rows(files));
    }

    static int Rows(int files) => (files + 3) / 4; // at most 4 in a row
    static int Columns(int files) => (files + Rows(files) - 1) / Rows(files); // and all rows about equally full

    public bool Dropping
    {
        set
        {
            if (dropping == value) return;
            dropping = value;
            Label();
        }
    }

    void Label()
    {
        title.Text = dropping ? "Drop to keep it here" : text;
        bool clears = kept && !dropping;
        clear.Visibility = clears ? Visibility.Visible : Visibility.Hidden;
        box = Fit(tiles.Count, Ui.Width(title.Text, 13.5, Ui.Medium) + (clears ? 14 + Ui.Width("Clear", 13.5, Ui.Regular) : 0));
        Height = box.H; // the width follows the bubble, see SidebarView.Draw
    }

    /// <param name="count">How many files are kept. 0 = these are recent files.</param>
    public void Show(IReadOnlyList<ShelfFile> files, int count)
    {
        kept = count > 0;
        text = kept ? $"{count} on the shelf" : files.Count > 0 ? "Recent files" : "Drop a file here to keep it handy";
        var old = tiles.ToList();
        tiles.Clear();
        foreach (var f in files.Take(Most))
        {
            var t = old.Find(x => x.File == f);
            if (t != null) old.Remove(t);
            else { t = new(f, () => DragOut?.Invoke(f)); Children.Add(t); t.Fan(false, tiles.Count, 1, false); }
            tiles.Add(t);
        }
        foreach (var t in old) Children.Remove(t);
        Label();
        Turned();
    }

    protected override void Turned() { for (int i = 0; i < tiles.Count; i++) tiles[i].Fan(On, i, Columns(tiles.Count), true); }

    sealed class Tile : Canvas
    {
        readonly TranslateTransform move = new(), lift = new();
        readonly RotateTransform turn = new(0, 29, 36);
        readonly TextBlock name;
        public readonly ShelfFile File;
        Point? pressed;
        (bool, int, int)? fanned;

        public Tile(ShelfFile file, Action drag)
        {
            File = file;
            (Width, Height) = (58, 72);
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            RenderTransform = new TransformGroup { Children = { turn, move } };
            var picture = file.Tile();
            picture.RenderTransform = lift;
            Children.Add(picture.At(2, 0));
            name = Ui.Text(10.5, 13, Ui.Regular, Ui.Dim, file.Name);
            (name.Width, name.TextAlignment) = (58, TextAlignment.Center);
            Children.Add(name.At(0, 59));
            this.At(18, 41);
            MouseEnter += (_, _) => Ui.Animate(lift, TranslateTransform.YProperty, -4, 0.3, Ui.Pop);
            MouseLeave += (_, _) => { Ui.Animate(lift, TranslateTransform.YProperty, 0, 0.3, Ui.Pop); pressed = null; };
            MouseLeftButtonDown += (_, e) => pressed = e.GetPosition(null);
            MouseLeftButtonUp += (_, _) => pressed = null;
            MouseMove += (_, e) =>
            {
                if (pressed is not { } from || (e.GetPosition(null) - from).Length < 5) return;
                pressed = null;
                drag();
            };
        }

        /// <summary>Spread out in rows, or stacked.</summary>
        public void Fan(bool open, int i, int columns, bool animate)
        {
            if (!open) columns = 0; // makes no difference then
            if (fanned == (open, i, columns)) return;
            fanned = (open, i, columns);
            SetZIndex(this, Most - i);
            int under = Math.Min(i, 3);
            double x = open ? i % columns * 66 : under * 5, y = open ? i / columns * 82 : 0, angle = open ? 0 : (under - 1) * 7, delay = open ? i * 0.035 + 0.06 : 0;
            if (!animate) { (move.X, move.Y, turn.Angle, name.Opacity) = (x, y, angle, open ? 1 : 0); return; }
            Ui.Animate(move, TranslateTransform.XProperty, x, 0.5, Ui.Pop, delay);
            Ui.Animate(move, TranslateTransform.YProperty, y, 0.5, Ui.Pop, delay);
            Ui.Animate(turn, RotateTransform.AngleProperty, angle, 0.5, Ui.Pop, delay);
            Ui.Animate(name, OpacityProperty, open ? 1 : 0, 0.25, Ui.Ease);
        }
    }
}
