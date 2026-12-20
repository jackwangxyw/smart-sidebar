using System.Windows.Threading;

namespace SmartSidebar;

/// <summary>Says when another window came to the front, or the front window changed size, like F11 in a browser.</summary>
sealed class Foreground : IDisposable
{
    const uint Came = 0x0003, Moved = 0x800B;
    readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    readonly Native.EventCallback callback; // Windows holds on to this, so it has to stay alive
    readonly Action changed;
    readonly nint frontHook;
    nint moveHook;
    bool pending;

    public Foreground(Action changed)
    {
        this.changed = changed;
        callback = OnEvent;
        frontHook = Native.SetWinEventHook(Came, Came, 0, callback, 0, 0, 0);
        FollowFront();
    }

    // Listening for moves everywhere would fire for every mouse movement, so only the front window's thread is followed.
    void FollowFront()
    {
        if (moveHook != 0) Native.UnhookWinEvent(moveHook);
        uint thread = Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint process);
        moveHook = thread == 0 ? 0 : Native.SetWinEventHook(Moved, Moved, 0, callback, process, thread, 0);
    }

    void OnEvent(nint hook, uint what, nint window, int item, int child, uint thread, uint time)
    {
        if (what == Came) FollowFront();
        else if (item != 0 || child != 0 || window != Native.GetForegroundWindow()) return; // a control or the text cursor moved, not the window
        if (pending) return;
        pending = true;
        dispatcher.BeginInvoke(DispatcherPriority.Background, () => { pending = false; changed(); });
    }

    public void Dispose()
    {
        Native.UnhookWinEvent(frontHook);
        if (moveHook != 0) Native.UnhookWinEvent(moveHook);
    }
}
