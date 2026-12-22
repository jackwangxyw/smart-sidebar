using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmartSidebar;

/// <summary>The sidebar's window. It shows what it's given and says what was clicked, the data comes from outside.</summary>
sealed class SidebarWindow : Window
{
    const int Music = (int)ItemId.Music, Claude = (int)ItemId.Claude, Codex = (int)ItemId.Codex, Load = (int)ItemId.System, ShelfItem = (int)ItemId.Shelf, TimerItem = (int)ItemId.Timer;

    readonly Player player;
    readonly Countdown timer;
    readonly Motion motion;
    readonly List<long>? frameTimes;
    readonly DispatcherTimer nextFrame = new(), timerTick = new(), look = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly bool[] running = new bool[6]; // whether the app behind an item runs
    Settings settings;
    Side side;
    Screen screen;
    Foreground? foreground;
    DragWatch? drags;
    nint handle, front;
    TimeSpan lastRender;
    long lastFrame;
    bool drawing, fullscreen, moving, dragOver, dragAnywhere, watched, used;

    public readonly SidebarView View;
    public event Action<Settings>? SettingsChanged;
    /// <summary>Whether somebody can see numbers that change by themselves: it's open, or a bubble with some is pinned.</summary>
    public event Action<bool>? Watched;
    /// <summary>Another window came to the front.</summary>
    public event Action<nint>? FrontChanged;
    public event Action<string[]>? FilesDropped;
    public event Action<ShelfFile>? FileTaken;

    public SidebarWindow(Settings settings, Player player, Countdown timer, string? framesFile = null)
    {
        (this.settings, this.player, this.timer, side) = (settings, player, timer, settings.Side);
        screen = Screens.Pick(Native.AllScreens(), settings.Monitor) ?? throw new InvalidOperationException("Windows reports no monitor");
        View = new(player, timer);
        motion = new([.. View.Panels.Select(p => p.Box)], Tall(screen), settings.Up);
        running[Load] = running[ShelfItem] = running[TimerItem] = true;

        Title = "Smart Sidebar";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly; // Windows copies a see-through window through normal memory anyway: the graphics card makes it no faster, and its driver takes 90 MB
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        AllowDrop = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = View;

        SourceInitialized += (_, _) => Attach();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(PutInPlace); // WPF resizes the window itself right after this
        PreviewMouseMove += (_, _) => Wake();
        MouseLeave += (_, _) => Wake();
        MouseWheel += (_, e) => Wheel(e.Delta / 120.0);
        Closed += (_, _) => { foreground?.Dispose(); drags?.Dispose(); };
        nextFrame.Tick += (_, _) => { Wake(); };
        timerTick.Tick += (_, _) => TimerChanged();
        look.Tick += (_, _) => LookBehind();
        Connect();
        ApplySettings();
        TimerChanged();
        if (framesFile != null)
        {
            frameTimes = new(1 << 18);
            Closed += (_, _) => File.WriteAllLines(framesFile, frameTimes.Select(t => t.ToString()));
        }
    }

    static double Tall(Screen s) => (s.Bottom - s.Top) / s.Scale;

    void Connect()
    {
        for (int i = 0; i < View.Icons.Length; i++) { int item = i; View.Icons[i].Click += () => { motion.Click(item); Wake(); }; }
        View.GearClicked += () => { motion.Settings = !motion.Settings; if (motion.Settings) View.Settings.ShowMonitors(InOrder()); Wake(); };
        View.Settings.Close += () => { motion.Settings = false; Wake(); };
        View.Settings.Holding += on => { motion.HoldSettings = on; Wake(); };
        View.Settings.Changed += Change;
        View.Music.BigClicked += () => Change(settings with { BigMusic = !settings.BigMusic });
        View.Timer.Changed += TimerChanged;
        View.Shelf.DragOut += DragOut;
        motion.Chime += () => { if (settings.Sound) Chime.Play(); };

        DragEnter += OnDrag; DragOver += OnDrag;
        DragLeave += (_, _) => { dragOver = false; FollowDrag(); };
        Drop += OnDrop;
    }

    // ---------- data coming in ----------

    /// <summary>The track, or whether it's playing, changed.</summary>
    public void ShowMusic()
    {
        running[Music] = player.Track != null;
        View.Music.Refresh();
        View.Icons[Music].Image = player.Track?.Cover;
        Arrange();
    }

    /// <param name="usage">Null when the app isn't running.</param>
    public void ShowUsage(ItemId item, Usage? usage)
    {
        int i = (int)item;
        running[i] = usage != null;
        if (usage != null)
        {
            ((UsagePanel)View.Panels[i]).Show(usage);
            View.Icons[i].Percent = usage.Now ?? 0;
            View.Icons[i].Caption = UsagePanel.Percent(usage.Now);
        }
        Arrange();
    }

    /// <param name="gpu">Null when this PC can't tell.</param>
    public void ShowLoad(double cpu, double ram, double? gpu)
    {
        View.Load.Show(cpu, ram, gpu);
        View.Icons[Load].Percent = cpu;
        View.Icons[Load].Caption = $"{Math.Round(cpu)}%";
    }

    /// <param name="kept">How many files are kept. 0 = these are recent files.</param>
    public void ShowShelf(IReadOnlyList<ShelfFile> files, int kept)
    {
        View.Shelf.Show(files, kept);
        View.Icons[ShelfItem].Caption = kept > 0 ? $"{kept}" : "Shelf";
        Wake();
    }

    /// <summary>Claude finished or wants something.</summary>
    public void Tell(Alert alert, string message)
    {
        View.Claude.Message(message, alert == Alert.Ask ? Ui.Amber : Ui.Green);
        Arrange();
        Raise(alert);
    }

    public void Raise(Alert alert) { if (settings.IsOn(ItemId.Claude)) motion.Raise(alert); Wake(); }
    public void ClearUsageAlert() { motion.ClearUsage(); Wake(); }

    /// <summary>The user is looking at Claude, so it has nothing left to tell.</summary>
    /// <param name="warnings">Also the ones about limits.</param>
    public void ClearClaude(bool warnings = true)
    {
        View.Claude.Message(null, default);
        if (warnings) motion.ClearClaude(); else motion.ClearMessage();
        Arrange();
    }

    public void DownloadLanded() { motion.Gulp(); Wake(); }

    public Settings Settings => settings;
    /// <summary>Claude or Codex is pinned, but not running.</summary>
    public bool PinnedAway => motion.Pinned is (Claude or Codex) and var i && !running[i];

    // ---------- settings ----------

    public void Change(Settings to)
    {
        settings = to;
        ApplySettings();
        SettingsChanged?.Invoke(to);
    }

    void ApplySettings()
    {
        View.Settings.Show(settings);
        motion.Order = [.. settings.FullOrder.Select(i => (int)i)];
        motion.RingSeconds = settings.RingSeconds;
        (motion.BarWidth, motion.BarLength) = (settings.BarWidth, settings.BarLength);
        View.Music.WheelDoes = settings.MusicWheel;
        if (View.Music.Big != settings.BigMusic) View.Music.Big = motion.BigMusic = settings.BigMusic;
        var on = Screens.Pick(Native.AllScreens(), settings.Monitor) ?? screen;
        if (side != settings.Side || on != screen) moving = true; // slides out, then comes back in over there
        else { moving = false; motion.Fit(Tall(screen), settings.Up); }
        Arrange();
        if (handle != 0) { CheckFront(); UpdateHidden(); }
    }

    // Which items are there.
    void Arrange()
    {
        for (int i = 0; i < motion.Items.Length; i++) motion.Items[i].Available = running[i] && settings.IsOn((ItemId)i);
        Wake();
    }

    static Screen[] InOrder() => [.. Native.AllScreens().OrderBy(s => s.Left).ThenBy(s => s.Top)];

    // ---------- timer ----------

    void TimerChanged()
    {
        if (timer.Finish())
        {
            if (settings.Sound) Chime.Play();
            if (motion.Open) View.Icons[TimerItem].Throb(); else motion.Ring();
        }
        View.Timer.Refresh();
        View.Icons[TimerItem].Percent = timer.Active ? timer.Left / timer.Set * 100 : 0;
        View.Icons[TimerItem].Caption = timer.Active ? Ui.Clock(Math.Ceiling(timer.Left)) : "Timer";
        motion.TimerRunning = timer.Running;
        motion.TimerLeft = timer.Left / timer.Set;
        timerTick.Stop();
        if (timer.Running)
        {
            timerTick.Interval = TimeSpan.FromSeconds(timer.Left % 0.5 + 0.005); // just after each half second
            timerTick.Start();
        }
        Wake();
    }

    void Wheel(double notches)
    {
        if (motion.Active == Music) View.Music.Wheel(notches);
        if (motion.Active == TimerItem) { timer.Scroll(notches); TimerChanged(); }
    }

    // ---------- files ----------

    void FollowDrag()
    {
        motion.Carrying = (dragOver || dragAnywhere) && !motion.Hold;
        View.Shelf.Dropping = motion.Carrying;
        Wake();
    }

    void OnDrag(object sender, DragEventArgs e)
    {
        bool files = !motion.Hold && e.Data.GetDataPresent(DataFormats.FileDrop);
        // never Move: the program the file comes from would delete it
        e.Effects = !files ? DragDropEffects.None : e.AllowedEffects.HasFlag(DragDropEffects.Link) ? DragDropEffects.Link : e.AllowedEffects & DragDropEffects.Copy;
        e.Handled = true;
        if (files == dragOver) return;
        dragOver = files;
        FollowDrag();
    }

    void OnDrop(object sender, DragEventArgs e)
    {
        OnDrag(sender, e);
        bool pocket = motion.Pocket && !motion.Swallowing, shelf = motion.Active == ShelfItem;
        dragOver = dragAnywhere = false;
        if (e.Effects != DragDropEffects.None && (pocket || shelf) && e.Data.GetData(DataFormats.FileDrop) is string[] { Length: > 0 } paths)
        {
            FilesDropped?.Invoke(paths);
            if (pocket)
            {
                motion.Drop();
                var tile = ShelfFile.Of(paths[0]).Tile();
                View.Pocket.Swallow(tile, e.GetPosition(View.Pocket), side == Side.Right ? 1 : -1, $"{settings.Shelf?.Length ?? 0} on the shelf");
            }
        }
        else e.Effects = DragDropEffects.None;
        FollowDrag();
    }

    void DragOut(ShelfFile file)
    {
        motion.Hold = true;
        Wake();
        var data = new DataObject();
        data.SetFileDropList([file.Path]);
        var result = DragDrop.DoDragDrop(this, data, DragDropEffects.Copy | DragDropEffects.Link); // the file itself stays where it is
        motion.Hold = false;
        Wake();
        if (result != DragDropEffects.None) FileTaken?.Invoke(file);
    }

    // ---------- the window ----------

    void Attach()
    {
        var source = (HwndSource)PresentationSource.FromVisual(this);
        handle = source.Handle;
        Native.AddExStyle(handle, Native.ToolWindow | Native.NoActivate);
        source.AddHook(OnMessage);
        PutInPlace();
        look.Start();
        foreground = new(CheckFront);
        drags = new(dragging => { dragAnywhere = dragging; FollowDrag(); });
        CheckFront();
    }

    nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message == Native.DisplayChange) Dispatcher.BeginInvoke(FollowScreens);
        if (message != Native.MouseActivate) return 0;
        handled = true;
        return Native.MouseActivateNo;
    }

    // A monitor came, went, or changed size.
    void FollowScreens()
    {
        if (motion.Settings) View.Settings.ShowMonitors(InOrder());
        var now = Screens.Pick(Native.AllScreens(), settings.Monitor);
        if (now == null || now == screen) return; // none: Windows is between two layouts and says so again when it's done
        Arrive(now);
    }

    void Arrive(Screen on)
    {
        (screen, side, moving) = (on, settings.Side, false);
        PutInPlace();
        motion.Enter(Tall(screen), settings.Up);
        CheckFront();
        UpdateHidden();
    }

    void PutInPlace()
    {
        int width = (int)Math.Round(Motion.Reach * screen.Scale), left = side == Side.Right ? screen.Right - width : screen.Left;
        Native.PlaceOnTop(handle, new(left, screen.Top, left + width, screen.Bottom));
        View.Draw(motion, side, 0);
    }

    // Back on top if another always-on-top window went over it, and out of the way of fullscreen apps.
    void CheckFront()
    {
        int middle = screen.Top + (int)((motion.Bar.Top + motion.Bar.Bottom) / 2 * screen.Scale), edge = side == Side.Right ? screen.Right - 1 : screen.Left;
        nint app = settings.HideForFullscreen ? Screens.FullscreenUnder(new(edge, middle, edge + 1, middle + 1), screen, Native.WindowsBelow(handle)) : 0;
        foreground?.Watch(app);
        if (app != 0 != fullscreen) { fullscreen = app != 0; UpdateHidden(); }
        if (!fullscreen) Native.BringToTop(handle);
        nint now = Native.GetForegroundWindow();
        if (now == front) return; // it only changed size
        front = now;
        FrontChanged?.Invoke(now);
    }

    void UpdateHidden()
    {
        bool hide = fullscreen || moving;
        if (motion.Hidden != hide) motion.Hidden = hide;
        if (!hide) Visibility = Visibility.Visible;
        look.IsEnabled = !hide;
        Wake();
    }

    // Copying from the screen waits for Windows to finish its frame, so not on this thread.
    async void LookBehind()
    {
        var beside = Backdrop.Beside(motion.Body(), screen, side);
        if (await Task.Run(() => Native.Pixels(beside)) is not { } pixels) return;
        if (Backdrop.Beside(motion.Body(), screen, side) != beside) return; // it moved meanwhile, so that may be the sidebar itself
        bool dark = Backdrop.Line(Backdrop.Light(pixels), View.OnDark);
        if (dark == View.OnDark) return;
        View.OnDark = dark;
        Wake();
    }

    // Draws only while something moves, so an idle sidebar costs nothing.
    void Wake()
    {
        if (drawing || handle == 0) return;
        drawing = true;
        nextFrame.Stop();
        CompositionTarget.Rendering += OnFrame;
    }

    void OnFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        if (time == lastRender) return; // WPF can raise this more than once for the same frame
        lastRender = time;

        long now = Stopwatch.GetTimestamp();
        frameTimes?.Add(now);
        double seconds = lastFrame == 0 ? 0 : Math.Min(0.05, Stopwatch.GetElapsedTime(lastFrame, now).TotalSeconds);
        lastFrame = now;

        for (int i = 0; i < motion.Items.Length; i++) motion.Resize(i, View.Panels[i].Box);
        motion.Mouse = ReadMouse();
        motion.Frame(seconds);
        if (moving && motion.OffScreen) Arrive(Screens.Pick(Native.AllScreens(), settings.Monitor) ?? screen);
        bool fading = View.Draw(motion, side, seconds);

        used |= motion.Open;
        bool watch = motion.Open || motion.Active is Load or Claude or Codex or Music;
        if (watch != watched) { watched = watch; Watched?.Invoke(watch); }

        // While it's open with the mouse off it, no mouse event will say when to close, so keep looking.
        if (fading || !motion.Settled || motion.Open && !IsMouseOver) return;
        CompositionTarget.Rendering -= OnFrame;
        drawing = false;
        if (used && !motion.Open)
        {
            used = false;
            GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true); // it won't need that memory until it's opened again, .NET would keep it
        }
        frameTimes?.Add(0); // marks a deliberate stop, so the gap after it is not a dropped frame
        if (motion.Hidden) Visibility = Visibility.Hidden; // not even an empty window over a fullscreen app
        if (motion.NextFrame is { } wait) { nextFrame.Interval = wait; nextFrame.Start(); }
        else lastFrame = 0;
    }

    MousePoint? ReadMouse()
    {
        if (!Native.GetCursorPos(out var p)) return null; // fails while the lock screen or a UAC prompt is up
        if (p.X < screen.Left || p.X >= screen.Right || p.Y < screen.Top || p.Y >= screen.Bottom) return null;
        int fromEdge = side == Side.Right ? screen.Right - 1 - p.X : p.X - screen.Left;
        return new(fromEdge / screen.Scale, (p.Y - screen.Top) / screen.Scale);
    }
}
