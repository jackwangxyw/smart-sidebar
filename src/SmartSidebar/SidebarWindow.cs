using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace SmartSidebar;

public sealed class SidebarWindow : Window
{
    const double Reach = 400; // widest bubble plus the strip, with room for the bounce

    // Blank stand-ins with the mockup's bubble sizes: music, Claude, Codex, system, shelf, timer
    static readonly ItemSize[] Bubbles = [new(219, 94), new(160, 94), new(160, 94), new(232, 94), new(296, 126), new(262, 94)];

    readonly Screen screen;
    readonly nint openTarget;
    readonly Motion motion;
    readonly BodyView body = new();
    readonly List<long>? frameTimes;
    TimeSpan lastRender;
    long lastFrame;
    bool running;

    public SidebarWindow(Screen screen, nint openTarget, string? framesFile)
    {
        (this.screen, this.openTarget) = (screen, openTarget);
        motion = new(Bubbles, (screen.Bottom - screen.Top) / screen.Scale, 0.5);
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
        MouseMove += (_, _) => Wake();
        MouseLeave += (_, _) => Wake();
        MouseLeftButtonUp += (_, _) => { if (openTarget != 0 && motion.Open) Native.SetForegroundWindow(openTarget); };
        if (framesFile != null)
        {
            frameTimes = new(1 << 18);
            Closed += (_, _) => File.WriteAllLines(framesFile, frameTimes.Select(t => t.ToString()));
        }
    }

    void Attach()
    {
        var source = (HwndSource)PresentationSource.FromVisual(this);
        Native.AddExStyle(source.Handle, Native.ToolWindow | Native.NoActivate);
        source.AddHook((nint _, int message, nint _, nint _, ref bool handled) =>
        {
            if (message != Native.MouseActivate) return 0;
            handled = true;
            return Native.MouseActivateNo;
        });
        int width = (int)Math.Round(Reach * screen.Scale);
        Native.PlaceOnTop(source.Handle, screen.Right - width, screen.Top, width, screen.Bottom - screen.Top);
        body.Draw(motion, Reach);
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
        body.Draw(motion, Reach);

        // While it's open with the mouse off it, no mouse event will say when to close, so keep looking.
        if (motion.Settled && (!motion.Open || IsMouseOver))
        {
            CompositionTarget.Rendering -= OnFrame;
            frameTimes?.Add(0); // marks a deliberate stop, so the gap after it is not a dropped frame
            running = false;
        }
    }

    MousePoint? ReadMouse()
    {
        if (!Native.GetCursorPos(out var p)) return null; // fails while the lock screen or a UAC prompt is up
        if (p.X < screen.Left || p.X >= screen.Right || p.Y < screen.Top || p.Y >= screen.Bottom) return null;
        return new((screen.Right - 1 - p.X) / screen.Scale, (p.Y - screen.Top) / screen.Scale);
    }
}
