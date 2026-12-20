using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace SmartSidebar;

public sealed class SidebarWindow : Window
{
    // Blank stand-ins with the mockup's bubble sizes: music, Claude, Codex, system, shelf, timer
    static readonly ItemSize[] Bubbles = [new(219, 94), new(160, 94), new(160, 94), new(232, 94), new(296, 126), new(262, 94)];

    readonly nint openTarget;
    readonly BodyView body = new();
    readonly List<long>? frameTimes;
    Settings settings;
    Settings? next; // waiting for the sidebar to slide out before they count
    Screen screen;
    Motion motion;
    Area place; // where the window is, in physical pixels
    Foreground? foreground;
    nint handle;
    TimeSpan lastRender;
    long lastFrame;
    bool running, fullscreen;

    public SidebarWindow(Settings settings, nint openTarget, string? framesFile)
    {
        (this.settings, this.openTarget) = (settings, openTarget);
        screen = Screens.Pick(Native.AllScreens(), settings.Monitor) ?? throw new InvalidOperationException("Windows reports no monitor");
        motion = NewMotion();
        Title = "Smart Sidebar";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Content = body;

        SourceInitialized += (_, _) => Attach();
        DpiChanged += (_, _) => Dispatcher.BeginInvoke(PutInPlace); // WPF resizes the window itself right after this
        MouseMove += (_, _) => Wake();
        MouseLeave += (_, _) => Wake();
        MouseLeftButtonUp += (_, _) => { if (openTarget != 0 && motion.Open) Native.SetForegroundWindow(openTarget); };
        Closed += (_, _) => foreground?.Dispose();
        if (framesFile != null)
        {
            frameTimes = new(1 << 18);
            Closed += (_, _) => File.WriteAllLines(framesFile, frameTimes.Select(t => t.ToString()));
        }
    }

    Motion NewMotion() => new(Bubbles, (screen.Bottom - screen.Top) / screen.Scale, settings.Up);

    void Attach()
    {
        var source = (HwndSource)PresentationSource.FromVisual(this);
        handle = source.Handle;
        Native.AddExStyle(handle, Native.ToolWindow | Native.NoActivate);
        source.AddHook(OnMessage);
        PutInPlace();
        foreground = new(CheckFront);
        CheckFront();
    }

    nint OnMessage(nint window, int message, nint w, nint l, ref bool handled)
    {
        if (message == Native.DisplayChange) Dispatcher.BeginInvoke(FollowScreens);
        if (message != Native.MouseActivate) return 0;
        handled = true;
        return Native.MouseActivateNo;
    }

    /// <summary>Slides out, then comes back in with the new settings.</summary>
    public void Apply(Settings changed)
    {
        next = changed;
        UpdateHidden();
    }

    // A monitor came, went, or changed size.
    void FollowScreens()
    {
        var now = Screens.Pick(Native.AllScreens(), settings.Monitor);
        if (now == null || now == screen) return; // none: Windows is between two layouts and says so again when it's done
        Rebuild(now);
    }

    void Rebuild(Screen on)
    {
        screen = on;
        if (next != null) (settings, next) = (next, null);
        motion = NewMotion();
        motion.StartOffScreen();
        PutInPlace();
        CheckFront();
        UpdateHidden();
    }

    // Only as tall as the sidebar needs. Every pixel of it costs time in every frame.
    void PutInPlace()
    {
        var (top, bottom) = motion.Extent;
        int width = (int)Math.Round(Motion.Reach * screen.Scale), left = settings.Side == Side.Right ? screen.Right - width : screen.Left;
        place = new(left, screen.Top + (int)Math.Floor(top * screen.Scale), left + width, screen.Top + (int)Math.Ceiling(bottom * screen.Scale));
        Native.PlaceOnTop(handle, place);
        Draw();
    }

    void Draw() => body.Draw(motion, settings.Side, (place.Right - place.Left) / screen.Scale, (place.Top - screen.Top) / screen.Scale);

    // Back on top if another always-on-top window went over it, and out of the way of fullscreen apps.
    void CheckFront()
    {
        int middle = screen.Top + (int)((motion.Bar.Top + motion.Bar.Bottom) / 2 * screen.Scale), edge = settings.Side == Side.Right ? screen.Right - 1 : screen.Left;
        nint app = Screens.FullscreenUnder(new(edge, middle, edge + 1, middle + 1), screen, Native.WindowsBelow(handle));
        foreground?.Watch(app);
        if (app != 0 != fullscreen) { fullscreen = app != 0; UpdateHidden(); }
        if (!fullscreen) Native.BringToTop(handle);
    }

    void UpdateHidden()
    {
        motion.Hidden = fullscreen || next != null;
        if (!motion.Hidden) Visibility = Visibility.Visible;
        Wake();
    }

    // Draws only while something moves, so an idle sidebar costs nothing.
    void Wake()
    {
        if (running) return;
        running = true;
        lastFrame = 0;
        CompositionTarget.Rendering += OnFrame;
    }

    void OnFrame(object? sender, EventArgs e)
    {
        var time = ((RenderingEventArgs)e).RenderingTime;
        if (time == lastRender) return; // WPF can raise this more than once for the same frame
        lastRender = time;

        long now = Stopwatch.GetTimestamp();
        frameTimes?.Add(now);
        double seconds = lastFrame == 0 ? 0 : Stopwatch.GetElapsedTime(lastFrame, now).TotalSeconds;
        lastFrame = now;

        motion.Mouse = ReadMouse();
        motion.Frame(seconds);
        if (next != null && motion.OffScreen) Rebuild(Screens.Pick(Native.AllScreens(), next.Monitor) ?? screen);
        Draw();

        // While it's open with the mouse off it, no mouse event will say when to close, so keep looking.
        if (motion.Settled && (!motion.Open || IsMouseOver))
        {
            CompositionTarget.Rendering -= OnFrame;
            running = false;
            frameTimes?.Add(0); // marks a deliberate stop, so the gap after it is not a dropped frame
            if (motion.Hidden) Visibility = Visibility.Hidden; // not even an empty window over a fullscreen app
        }
    }

    MousePoint? ReadMouse()
    {
        if (!Native.GetCursorPos(out var p)) return null; // fails while the lock screen or a UAC prompt is up
        if (p.X < screen.Left || p.X >= screen.Right || p.Y < screen.Top || p.Y >= screen.Bottom) return null;
        int fromEdge = settings.Side == Side.Right ? screen.Right - 1 - p.X : p.X - screen.Left;
        return new(fromEdge / screen.Scale, (p.Y - screen.Top) / screen.Scale);
    }
}
