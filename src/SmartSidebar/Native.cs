using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SmartSidebar;

static class Native
{
    public const int ClickThrough = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
    public const int DisplayChange = 0x7E, MouseActivate = 0x21, MouseActivateNo = 3;
    const int ExStyle = -20;

    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; public readonly Area Area => new(Left, Top, Right, Bottom); }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MonitorInfo
    {
        public int Size; public Rect Monitor, Work; public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DisplayDevice
    {
        public int Size;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Key;
    }
    delegate bool MonitorCallback(nint monitor, nint dc, nint rect, nint data);
    public delegate void EventCallback(nint hook, uint what, nint window, int item, int child, uint thread, uint time);

    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string adapter, uint index, ref DisplayDevice device, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] static extern nint GetWindowLongPtrW(nint window, int index);
    [DllImport("user32.dll", SetLastError = true)] static extern nint SetWindowLongPtrW(nint window, int index, nint value);
    [DllImport("user32.dll", SetLastError = true)] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, uint flags);
    [DllImport("user32.dll")] static extern nint GetTopWindow(nint parent);
    [DllImport("user32.dll")] static extern nint GetWindow(nint window, uint which);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] static extern bool IsZoomed(nint window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(nint window, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(nint window, char[] name, int length);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [DllImport("user32.dll")] public static extern nint SetWinEventHook(uint from, uint to, nint module, EventCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] public static extern bool UnhookWinEvent(nint hook);

    public static List<Screen> AllScreens()
    {
        var screens = new List<Screen>();
        EnumDisplayMonitors(0, 0, (monitor, _, _, _) =>
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>(), Device = "" };
            // A monitor can vanish between being listed and being asked about. Windows announces that change separately.
            if (!GetMonitorInfoW(monitor, ref info) || GetDpiForMonitor(monitor, 0, out uint dpi, out _) != 0) return true;
            // \\.\DISPLAY1 gets renumbered, the device path behind it doesn't
            var device = new DisplayDevice { Size = Marshal.SizeOf<DisplayDevice>() };
            string id = EnumDisplayDevicesW(info.Device, 0, ref device, 1) ? device.Id : info.Device;
            var m = info.Monitor;
            screens.Add(new(id, (info.Flags & 1) != 0, m.Left, m.Top, m.Right, m.Bottom, dpi / 96.0));
            return true;
        }, 0);
        return screens;
    }

    public static string ClassOf(nint window)
    {
        var name = new char[64];
        return new(name, 0, GetClassNameW(window, name, name.Length));
    }

    /// <summary>Visible windows from front to back, without <paramref name="self"/>.</summary>
    public static IEnumerable<Beneath> WindowsBelow(nint self)
    {
        for (nint w = GetTopWindow(0); w != 0; w = GetWindow(w, 2))
        {
            if (w == self || !IsWindowVisible(w) || IsIconic(w) || !GetWindowRect(w, out var rect)) continue;
            if (DwmGetWindowAttribute(w, 14, out int cloaked, 4) == 0 && cloaked != 0) continue; // on another virtual desktop
            yield return new(w, rect.Area, IsZoomed(w), (GetWindowLongPtrW(w, ExStyle) & (ClickThrough | NoActivate)) != 0, ClassOf(w) is "Progman" or "WorkerW");
        }
    }

    public static void AddExStyle(nint window, int style) => SetWindowLongPtrW(window, ExStyle, GetWindowLongPtrW(window, ExStyle) | style);

    public static void PlaceOnTop(nint window, Area a)
    {
        if (!SetWindowPos(window, -1, a.Left, a.Top, a.Right - a.Left, a.Bottom - a.Top, 0x10)) throw new Win32Exception(); // 0x10 = don't activate
    }

    public static void BringToTop(nint window)
    {
        if (!SetWindowPos(window, -1, 0, 0, 0, 0, 0x10 | 1 | 2)) throw new Win32Exception(); // keep size and place
    }
}
