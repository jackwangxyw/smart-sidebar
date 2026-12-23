using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SmartSidebar;

sealed class SettingsPanel : Panel
{
    const double Inner = 292, RowHeight = 32;
    static readonly (ItemId Id, string Name, string Icon)[] Names =
        [(ItemId.Music, "Music", "music"), (ItemId.Claude, "Claude usage", "claude"), (ItemId.Codex, "Codex usage", "codex"), (ItemId.System, "System", "pc"), (ItemId.Shelf, "Shelf", "shelf"), (ItemId.Timer, "Timer", "timer")];

    readonly List<(TextBlock? Tab, FrameworkElement Page, string Name)> pages = [];
    readonly StackPanel nav = new() { Orientation = Orientation.Horizontal };
    readonly TextBlock title = Ui.Text(16, 20, Ui.Medium, Ui.Ink, "");
    readonly Tap back;
    int shown;
    readonly Choice<Side> side = new([("Left", Side.Left), ("Right", Side.Right)]);
    readonly Choice<double> up = new([("1/4 up", 0.25), ("Halfway", 0.5), ("3/4 up", 0.75)]);
    readonly Choice<double> ring = new([("5 s", 5), ("15 s", 15), ("1 min", 60), ("Hover", 0)]);
    readonly Choice<MusicWheel> wheel = new([("Scrub", MusicWheel.Scrub), ("Volume", MusicWheel.Volume)]);
    readonly Slide height = new("Height", 0.08, 0.92), width = new("Bar width", Settings.ThinnestBar, Settings.ThickestBar), length = new("Bar length", Settings.ShortestBar, Settings.LongestBar);
    readonly Border monitors = new();
    Choice<string>? monitor;
    readonly Switch fullscreen = new("Hide for fullscreen apps"), startup = new("Start with Windows"), downloads = new("Recent downloads"), screenshots = new("Recent screenshots"), sound = new("Sound"), claudeCode = new("Connect to Claude Code");
    readonly Canvas rows = new() { Width = Inner, Height = RowHeight * Names.Length };
    readonly Dictionary<ItemId, Switch> items = [];
    readonly StackPanel folders = new();
    readonly TextBlock notice = Small(), usageProblem = Small();
    Settings settings = new();
    ItemId? dragged;

    public event Action<Settings>? Changed;
    public event Action<bool>? StartupChanged, ClaudeCodeChanged, Holding;
    public event Action? Close, Quit, AddFolder;

    public SettingsPanel()
    {
        (Width, Height) = (340, 436);
        Add(nav, 24, 26);
        back = new Tap(new StackPanel { Orientation = Orientation.Horizontal, Children = { new Icon("back", 18, 1.8), title } }, pressed: 0.95) { Visibility = Visibility.Hidden }.Named("Back");
        title.Margin = new(6, 0, 0, 0);
        Add(back, 18, 26);

        // A page with a tab, or an item's own page, opened from its row, when it has no tab
        int Page(string name, bool tab, params UIElement[] parts)
        {
            var stack = new StackPanel { Width = Inner };
            foreach (var part in parts) stack.Children.Add(part);
            var page = new ScrollViewer { Content = stack, Width = Inner, Height = 324, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false, RenderTransform = new TranslateTransform() };
            Glide(page);
            Add(page, 24, 68);
            int index = pages.Count;
            TextBlock? text = null;
            if (tab)
            {
                text = Ui.Text(16, 20, Ui.Medium, Ui.Faint, name);
                var tap = new Tap(text, pressed: 0.95) { Margin = new(0, 0, 16, 0) }.Named(name);
                tap.Click += () => Turn(index);
                nav.Children.Add(tap);
            }
            pages.Add((text, page, name));
            return index;
        }

        var add = new Tap(Ui.Text(13, 16, Ui.Regular, Ui.Dim, "Add a folder"), pressed: 0.97) { Height = RowHeight, HorizontalAlignment = HorizontalAlignment.Left };
        add.Click += () => AddFolder?.Invoke();
        Page("Bar", true, Field("Side", side), Field("Height", up, height), Field("Size when closed", Short("Width", width), Short("Length", length)));
        int itemsPage = Page("Items", true, rows);
        back.Click += () => Turn(itemsPage);
        Page("General", true, Field("Monitor", monitors), fullscreen, startup);
        var more = new Dictionary<ItemId, int>
        {
            [ItemId.Music] = Page("Music", false, Field("Mouse wheel", wheel)),
            [ItemId.Claude] = Page("Claude usage", false, claudeCode, usageProblem),
            [ItemId.Shelf] = Page("Shelf", false, downloads, screenshots, folders, add),
            [ItemId.Timer] = Page("Timer", false, Field("When time's up, ring for", ring), sound),
        };
        Turn(0);

        var close = new Tap(new Icon("x", 13, 1.6), Color.FromArgb(0x18, 255, 255, 255), Color.FromArgb(0x30, 255, 255, 255)) { CornerRadius = new(14) }.Size(28, 28).Named("Close settings");
        close.Click += () => Close?.Invoke();
        Add(close, 340 - 24 - 28, 22);
        var quit = new Tap(Ui.Text(13, 16, Ui.Regular, Ui.Dim, "Quit"), pressed: 0.95) { Padding = new(0, 4, 8, 4) }.Named("Quit Smart Sidebar");
        quit.Click += () => Quit?.Invoke();
        Add(quit, 24, 398);
        notice.TextAlignment = TextAlignment.Right; notice.Width = 230;
        Add(notice, 86, 403);

        side.Picked += v => Change(settings with { Side = v });
        up.Picked += v => Change(settings with { Up = v });
        foreach (var s in new[] { height, width, length }) s.Held += on => Holding?.Invoke(on);
        height.Moved += v => Change(settings with { Up = Math.Round(v, 3) });
        width.Moved += v => Change(settings with { BarWidth = Math.Round(v * 2) / 2 });
        length.Moved += v => Change(settings with { BarLength = Math.Round(v) });
        wheel.Picked += v => Change(settings with { MusicWheel = v });
        ring.Picked += v => Change(settings with { RingSeconds = v });
        fullscreen.Flipped += v => Change(settings with { HideForFullscreen = v });
        startup.Flipped += v => StartupChanged?.Invoke(v);
        claudeCode.Flipped += v => ClaudeCodeChanged?.Invoke(v);
        downloads.Flipped += v => Change(settings with { Downloads = v });
        screenshots.Flipped += v => Change(settings with { Screenshots = v });
        sound.Flipped += v => Change(settings with { Sound = v });

        foreach (var (id, name, icon) in Names)
        {
            var row = items[id] = new(name, icon, more.TryGetValue(id, out int page) ? () => Turn(page) : null) { RenderTransform = new TranslateTransform() };
            row.Flipped += on => Change(settings.Turn(id, on));
            row.Dragged += y => DragRow(id, y);
            row.Dropped += () => { dragged = null; PlaceRows(true); };
            rows.Children.Add(row);
        }
    }

    public override ItemSize Box => Motion.SettingsSize;
    public bool Startup { set => startup.On = value; }
    public bool ClaudeCode { set => claudeCode.On = value; }
    public string Notice { set => notice.Text = value; }
    public string UsageProblem { set => usageProblem.Text = value; }

    static TextBlock Label(string text) { var t = Ui.Text(13, 16, Ui.Regular, Ui.Dim, text); t.Margin = new(0, 0, 0, 7); return t; }

    // A slider with its name on its left
    static StackPanel Short(string label, Slide slide)
    {
        var text = Ui.Text(13, 16, Ui.Regular, Ui.Dim, label);
        (text.Width, text.VerticalAlignment) = (56, VerticalAlignment.Center);
        (slide.Width, slide.Margin) = (Inner - 56, new());
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { text, slide } };
    }

    static StackPanel Field(string label, params UIElement[] controls)
    {
        var f = new StackPanel { Margin = new(0, 0, 0, 15), Children = { Label(label) } };
        foreach (var c in controls) f.Children.Add(c);
        return f;
    }

    // The wheel slides the page there instead of jumping 48 px.
    static readonly DependencyProperty OffsetProperty = DependencyProperty.RegisterAttached("Offset", typeof(double), typeof(SettingsPanel), new(0.0, (d, e) => ((ScrollViewer)d).ScrollToVerticalOffset((double)e.NewValue)));

    static void Glide(ScrollViewer page)
    {
        double to = 0;
        page.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            to = Math.Clamp((Math.Abs(page.VerticalOffset - to) < 1 ? page.VerticalOffset : to) - e.Delta * 0.6, 0, page.ScrollableHeight);
            Ui.Animate(page, OffsetProperty, to, 0.35, Ui.Glide); // starts from where it is, so notches in a row keep it moving
        };
    }

    // An item's page slides in from the right, and going back slides Items in from the left.
    void Turn(int page)
    {
        bool item = pages[page].Tab == null, wasItem = pages[shown].Tab == null;
        for (int i = 0; i < pages.Count; i++)
        {
            if (pages[i].Tab is { } tab) tab.Foreground = i == page ? Ui.Ink : Ui.Faint;
            pages[i].Page.Visibility = i == page ? Visibility.Visible : Visibility.Hidden;
        }
        nav.Visibility = item ? Visibility.Hidden : Visibility.Visible;
        back.Visibility = item ? Visibility.Visible : Visibility.Hidden;
        title.Text = pages[page].Name;
        if (item != wasItem)
        {
            var to = pages[page].Page; var move = (TranslateTransform)to.RenderTransform;
            move.BeginAnimation(TranslateTransform.XProperty, null); to.BeginAnimation(OpacityProperty, null); // the last slide's held values would hide the new start
            move.X = item ? 60 : -60;
            to.Opacity = 0;
            Ui.Animate(move, TranslateTransform.XProperty, 0, 0.35, Ui.Glide);
            Ui.Animate(to, OpacityProperty, 1, 0.25, Ui.Ease);
        }
        shown = page;
    }

    void Change(Settings to) { if (to == settings) return; bool order = to.Order != settings.Order; Changed?.Invoke(to); if (order) PlaceRows(true); } // the window calls Show

    public void Show(Settings s)
    {
        settings = s;
        side.Value = s.Side; up.Value = s.Up; height.Value = s.Up; width.Value = s.BarWidth; length.Value = s.BarLength; wheel.Value = s.MusicWheel; ring.Value = s.RingSeconds;
        fullscreen.On = s.HideForFullscreen; downloads.On = s.Downloads; screenshots.On = s.Screenshots; sound.On = s.Sound;
        if (monitor != null) monitor.Value = s.Monitor ?? "";
        foreach (var (id, row) in items) row.On = s.IsOn(id);
        if (dragged == null) PlaceRows(false);
        folders.Children.Clear();
        foreach (string folder in s.Folders ?? [])
        {
            string name = Files.FolderName(folder);
            var text = Ui.Text(13, 16, Ui.Regular, Ui.Ink, name);
            (text.Width, text.VerticalAlignment, text.HorizontalAlignment) = (240, VerticalAlignment.Center, HorizontalAlignment.Left);
            var remove = new Tap(new Icon("x", 11, 1.8, Ui.Dim)) { HorizontalAlignment = HorizontalAlignment.Right }.Size(28, 28).Named("Remove " + name);
            remove.Click += () => Change(settings with { Folders = [.. settings.Folders!.Where(f => f != folder)] });
            folders.Children.Add(new Grid { Height = RowHeight, Children = { text, remove } });
        }
    }

    /// <summary>Monitors from left to right.</summary>
    public void ShowMonitors(IReadOnlyList<Screen> screens)
    {
        monitors.Child = monitor = new([("Main", ""), .. screens.Select((s, i) => ($"{i + 1}", s.Id))]) { Value = settings.Monitor ?? "" };
        monitor.Picked += v => Change(settings with { Monitor = v.Length > 0 ? v : null });
    }

    void PlaceRows(bool slide)
    {
        var order = settings.FullOrder;
        foreach (var (id, row) in items)
        {
            if (id == dragged) continue;
            var move = (TranslateTransform)row.RenderTransform;
            double y = Array.IndexOf(order, id) * RowHeight;
            Ui.Animate(move, TranslateTransform.YProperty, y, slide ? 0.3 : 0, Ui.Pop);
            SetZIndex(row, 0);
        }
    }

    void DragRow(ItemId id, double y)
    {
        dragged = id;
        var row = items[id];
        double top = Math.Clamp(Mouse.GetPosition(rows).Y - y, 0, rows.Height - RowHeight);
        var move = (TranslateTransform)row.RenderTransform;
        move.BeginAnimation(TranslateTransform.YProperty, null);
        move.Y = top;
        SetZIndex(row, 1);
        int to = (int)Math.Round(top / RowHeight);
        if (Array.IndexOf(settings.FullOrder, id) != to) Change(settings.MoveItem(id, to));
    }

    /// <summary>Buttons in a row of which one is chosen.</summary>
    sealed class Choice<T> : Border where T : notnull
    {
        readonly List<(T Value, SolidColorBrush Fill, TextBlock Text)> options = [];
        public event Action<T>? Picked;

        public Choice((string Name, T Value)[] all)
        {
            Background = Ui.Well; CornerRadius = new(16); Padding = new(4); Height = 37;
            var grid = new Grid();
            for (int i = 0; i < all.Length; i++)
            {
                var (name, value) = all[i];
                grid.ColumnDefinitions.Add(new());
                var text = Ui.Text(13, 16, Ui.Regular, Ui.Dim, name);
                var fill = new SolidColorBrush(Colors.Transparent);
                var tap = new Tap(text, pressed: 0.97) { CornerRadius = new(12) }.Named(name);
                var option = new Border { Background = fill, CornerRadius = new(12), Child = tap };
                tap.Click += () => Picked?.Invoke(value);
                Grid.SetColumn(option, i);
                grid.Children.Add(option);
                options.Add((value, fill, text));
            }
            Child = grid;
        }

        public T Value
        {
            set
            {
                foreach (var (v, fill, text) in options)
                {
                    bool on = v.Equals(value);
                    Ui.Animate(fill, on ? Ui.Chosen : Color.FromArgb(0, Ui.Chosen.R, Ui.Chosen.G, Ui.Chosen.B), 0.2);
                    text.Foreground = on ? Ui.Ink : Ui.Dim;
                }
            }
        }
    }

    /// <summary>A slider. While it's dragged the thumb stays under the mouse, whatever the setting rounds to.</summary>
    sealed class Slide : FrameworkElement
    {
        const double Thumb = 8, Tall = 30;
        static readonly DependencyProperty GrowProperty = DependencyProperty.Register(nameof(Grow), typeof(double), typeof(Slide), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        readonly double low, high;
        double value, held;
        public event Action<double>? Moved;
        public event Action<bool>? Held;

        public Slide(string name, double low, double high)
        {
            (this.low, this.high) = (low, high);
            (Width, Height, Margin, Cursor) = (Inner, Tall, new(0, 5, 0, 0), Cursors.Hand);
            this.Named(name);
            MouseEnter += (_, _) => Swell();
            MouseLeave += (_, _) => Swell();
            MouseLeftButtonDown += (_, e) => { e.Handled = true; if (!CaptureMouse()) return; Held?.Invoke(true); Swell(); Follow(e); }; // only a capture is sure to end in LostMouseCapture
            MouseMove += (_, e) => { if (IsMouseCaptured) Follow(e); };
            MouseLeftButtonUp += (_, e) => { e.Handled = true; ReleaseMouseCapture(); };
            LostMouseCapture += (_, _) => { Held?.Invoke(false); Swell(); };
        }

        double Grow { get => (double)GetValue(GrowProperty); set => SetValue(GrowProperty, value); }
        void Swell() => Ui.Animate(this, GrowProperty, IsMouseCaptured ? 1 : IsMouseOver ? 0.5 : 0, 0.25, Ui.Pop);

        void Follow(MouseEventArgs e)
        {
            held = low + (high - low) * Math.Clamp((e.GetPosition(this).X - Thumb) / (Width - 2 * Thumb), 0, 1);
            InvalidateVisual();
            Moved?.Invoke(held);
        }

        public double Value { set { this.value = value; InvalidateVisual(); } }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new(RenderSize));
            double shown = IsMouseCaptured ? held : value, x = Thumb + (Width - 2 * Thumb) * Math.Clamp((shown - low) / (high - low), 0, 1), track = 5 + Grow, r = Thumb + 2.5 * Grow;
            dc.DrawRoundedRectangle(Ui.Track, null, new(0, (Tall - track) / 2, Width, track), track / 2, track / 2);
            dc.DrawRoundedRectangle(Ui.Ink, null, new(0, (Tall - track) / 2, x, track), track / 2, track / 2);
            dc.DrawEllipse(Ui.Ink, null, new(x, Tall / 2), r, r);
        }
    }

    /// <summary>A row with a name and an on/off switch. Clicking anywhere on it flips it, and the ones with an icon can be dragged.</summary>
    sealed class Switch : Grid
    {
        readonly SolidColorBrush track = new(Ui.Chosen), knob = new(Ui.Rgb(0x9ba0a8));
        readonly TranslateTransform move = new();
        bool on, dragging;
        Point? pressed;
        public event Action<bool>? Flipped;
        public event Action<double>? Dragged;
        public event Action? Dropped;

        public Switch(string name, string? icon = null, Action? open = null)
        {
            (Width, Height, Background, Cursor) = (Inner, RowHeight, Brushes.Black, Cursors.Hand);
            this.Named(name);
            var text = Ui.Text(13, 16, Ui.Regular, Ui.Ink, name);
            (text.VerticalAlignment, text.Margin) = (VerticalAlignment.Center, new(icon == null ? 0 : 32, 0, 0, 0));
            Children.Add(text);
            if (icon != null) Children.Add(new Icon(icon, 20, 1.6) { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center });
            var dot = new Border { Width = 16, Height = 16, CornerRadius = new(8), Background = knob, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(3, 0, 0, 0), RenderTransform = move };
            Children.Add(new Border { Width = 38, Height = 22, CornerRadius = new(11), Background = track, HorizontalAlignment = HorizontalAlignment.Right, Child = dot });
            if (open != null)
            {
                var more = new Tap(new Icon("more", 16, 1.8, Ui.Faint), Colors.Transparent, Color.FromArgb(0x18, 255, 255, 255)) { CornerRadius = new(14), HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 0, 46, 0) }.Size(28, 28).Named(name + " settings");
                more.Click += open;
                Children.Add(more);
            }

            MouseLeftButtonDown += (_, e) => { e.Handled = true; if (CaptureMouse()) pressed = e.GetPosition(this); };
            MouseMove += (_, e) =>
            {
                if (icon == null || pressed is not { } from) return;
                if (dragging |= Math.Abs(e.GetPosition(this).Y - from.Y) > 5) Dragged?.Invoke(from.Y);
            };
            MouseLeftButtonUp += (_, e) =>
            {
                if (pressed == null) return;
                e.Handled = true;
                bool click = !dragging && new Rect(RenderSize).Contains(e.GetPosition(this));
                ReleaseMouseCapture();
                if (click) Flipped?.Invoke(!on);
            };
            LostMouseCapture += (_, _) => { pressed = null; if (dragging) { dragging = false; Dropped?.Invoke(); } };
        }

        public bool On
        {
            set
            {
                if (on == value) return;
                on = value;
                Ui.Animate(move, TranslateTransform.XProperty, on ? 16 : 0, 0.35, Ui.Pop);
                Ui.Animate(track, on ? Ui.Rgb(0xf4f5f7) : Ui.Chosen, 0.2);
                Ui.Animate(knob, on ? Colors.Black : Ui.Rgb(0x9ba0a8), 0.2);
            }
        }
    }
}
