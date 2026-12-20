using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SmartSidebar;

/// <summary>Bounds in physical pixels. Scale is 1 at 96 dpi.</summary>
public sealed record Screen(string Name, int Left, int Top, int Right, int Bottom, double Scale);

static class Native
{
    public const int ExStyle = -20, ToolWindow = 0x80, NoActivate = 0x08000000;
    public const int MouseActivate = 0x21, MouseActivateNo = 3;
    static readonly nint Topmost = -1;

    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size; public Rect Monitor, Work; public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    delegate bool MonitorCallback(nint monitor, nint dc, nint rect, nint data);

    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll", SetLastError = true)] static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);

    /// <param name="name">A device name like \\.\DISPLAY1, or null for the primary.</param>
    public static Screen FindScreen(string? name)
    {
        Screen? found = null;
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Device = "" };
            if (!GetMonitorInfoW(monitor, ref info)) throw new Win32Exception();
            if (name == null ? (info.Flags & 1) == 0 : info.Device != name) return true;
            Marshal.ThrowExceptionForHR(GetDpiForMonitor(monitor, 0, out uint dpi, out uint _));
            found = new(info.Device, info.Monitor.Left, info.Monitor.Top, info.Monitor.Right, info.Monitor.Bottom, dpi / 96.0);
            return false;
        }, 0);
        return found ?? throw new InvalidOperationException($"No monitor called {name ?? "primary"}");
    }

    public static void AddExStyle(nint window, int style) => SetWindowLongPtrW(window, ExStyle, GetWindowLongPtrW(window, ExStyle) | style);

    public static void PlaceOnTop(nint window, int x, int y, int w, int h)
    {
        const uint noActivate = 0x10;
        if (!SetWindowPos(window, Topmost, x, y, w, h, noActivate)) throw new Win32Exception();
    }
}
