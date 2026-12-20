using System.Diagnostics;

namespace SmartSidebar;

/// <summary>
/// Says when something is being dragged out of Explorer or off the desktop. While that goes on the mouse belongs to a hidden
/// helper window, and Windows reports who gets the mouse. Drags from other programs are only noticed once they touch the
/// sidebar, because from out here dragging text looks the same as dragging a file.
/// </summary>
sealed class DragWatch : IDisposable
{
    const uint Captured = 0x0008, Released = 0x0009;
    readonly Native.EventCallback callback; // Windows holds on to this, so it has to stay alive
    readonly nint hook;
    nint helper;

    public DragWatch(Action<bool> changed)
    {
        callback = (_, what, window, _, _, _, _) =>
        {
            if (what == Captured && Native.ClassOf(window) == "CLIPBRDWNDCLASS" && FromExplorer(window)) { helper = window; changed(true); }
            else if (what == Released && helper != 0 && window == helper) { helper = 0; changed(false); }
        };
        hook = Native.SetWinEventHook(Captured, Released, 0, callback, 0, 0, 0);
    }

    static bool FromExplorer(nint window)
    {
        Native.GetWindowThreadProcessId(window, out uint id);
        try
        {
            using var process = Process.GetProcessById((int)id);
            return process.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; } // it has already exited
    }

    public void Dispose() => Native.UnhookWinEvent(hook);
}
