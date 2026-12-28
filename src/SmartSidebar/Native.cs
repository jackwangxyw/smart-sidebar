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
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct ProcessEntry
    {
        public int Size, Usage, Id; public nint Heap; public int Module, Threads, Parent, Priority, Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
    }
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo { public int Size, Width, Height; public short Planes, Bits; public int Compression, ImageSize, X, Y, Used, Important; }
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public nint Type; public int X, Y, Data, Flags, Time; public nint Extra; }
    delegate bool WindowCallback(nint window, nint data);
    delegate bool MonitorCallback(nint monitor, nint dc, nint rect, nint data);
    public delegate void EventCallback(nint hook, uint what, nint window, int item, int child, uint thread, uint time);

    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(nint dc, nint clip, MonitorCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplayDevicesW(string adapter, uint index, ref DisplayDevice device, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] static extern nint GetDC(nint window);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int fromX, int fromY, uint how);
    [DllImport("gdi32.dll")] static extern int GetDIBits(nint dc, nint bitmap, uint first, uint lines, byte[] pixels, ref BitmapInfo info, uint colors);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint o);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint window);
    [DllImport("user32.dll")] static extern uint SendInput(uint count, in MouseInput input, int size);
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

    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint window, char[] text, int length);
    [DllImport("user32.dll")] static extern bool ShowWindow(nint window, int how);
    [DllImport("kernel32.dll", SetLastError = true)] static extern nint CreateToolhelp32Snapshot(uint what, int process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32FirstW(nint snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool Process32NextW(nint snapshot, ref ProcessEntry entry);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint access, bool inherit, int process);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackageFamilyName(nint process, ref int length, char[] name);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(nint process, uint flags, char[] path, ref int length);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint handle);

    [StructLayout(LayoutKind.Sequential)] struct InputInfo { public int Size; public uint Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref InputInfo info);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] public static extern bool IsWindow(nint window);

    /// <summary>When the mouse or keyboard was last used, in Windows' own milliseconds.</summary>
    public static uint LastInput()
    {
        var info = new InputInfo { Size = Marshal.SizeOf<InputInfo>() };
        GetLastInputInfo(ref info);
        return info.Time;
    }

    /// <summary>Some key or mouse button is down, or was since the last call. Which one doesn't matter. Volume and media keys don't count.</summary>
    public static bool AnyPressed()
    {
        bool pressed = false;
        for (int key = 1; key < 0xFF; key++) if (key is < 0xA6 or > 0xB7) pressed |= GetAsyncKeyState(key) != 0;
        return pressed;
    }

    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint window, uint which);
    public static nint WindowUnder(Point p) => GetAncestor(WindowFromPoint(p), 2); // 2 = the whole window, not the control in it

    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(nint handle, uint milliseconds);

    public static bool Runs(int process)
    {
        nint handle = OpenProcess(0x100000, false, process); // 0x100000 = only wait for it
        if (handle == 0) return false;
        bool ended = WaitForSingleObject(handle, 0) == 0;
        CloseHandle(handle);
        return !ended;
    }

    public static Dictionary<int, (int Parent, string Name)> Processes()
    {
        nint snapshot = CreateToolhelp32Snapshot(2, 0); // 2 = processes
        if (snapshot == -1) throw new Win32Exception();
        var all = new Dictionary<int, (int, string)>();
        var entry = new ProcessEntry { Size = Marshal.SizeOf<ProcessEntry>() };
        for (bool more = Process32FirstW(snapshot, ref entry); more; more = Process32NextW(snapshot, ref entry)) all[entry.Id] = (entry.Parent, entry.Name);
        CloseHandle(snapshot);
        return all;
    }

    /// <summary>Null when Windows doesn't let us look or it has already exited.</summary>
    public static string? PathOf(int process)
    {
        nint handle = OpenProcess(0x1000, false, process); // 0x1000 = only basic information
        if (handle == 0) return null;
        var path = new char[1024]; int length = path.Length;
        bool got = QueryFullProcessImageNameW(handle, 0, path, ref length);
        CloseHandle(handle);
        return got ? new(path, 0, length) : null;
    }

    /// <summary>The package a process was installed with from the Store, null when it wasn't.</summary>
    public static string? FamilyOf(int process)
    {
        nint handle = OpenProcess(0x1000, false, process);
        if (handle == 0) return null;
        var name = new char[256]; int length = name.Length;
        int error = GetPackageFamilyName(handle, ref length, name);
        CloseHandle(handle);
        return error == 0 ? new(name, 0, length - 1) : null; // without the zero at the end
    }

    /// <summary>Windows with a title from front to back, on all virtual desktops.</summary>
    public static List<(nint Window, int Process, string Title)> TitledWindows()
    {
        var all = new List<(nint, int, string)>();
        var text = new char[512];
        EnumWindows((w, _) =>
        {
            if (!IsWindowVisible(w) || (GetWindowLongPtrW(w, ExStyle) & ToolWindow) != 0) return true;
            int length = GetWindowTextW(w, text, text.Length);
            if (length == 0) return true;
            GetWindowThreadProcessId(w, out uint process);
            all.Add((w, (int)process, new(text, 0, length)));
            return true;
        }, 0);
        return all;
    }

    /// <summary>Goes to a window. If it's on another virtual desktop, Windows switches there.</summary>
    /// <returns>False when Windows refused.</returns>
    public static bool GoTo(nint window)
    {
        if (IsIconic(window)) ShowWindow(window, 9); // 9 = restore
        // Windows only lets the program do this that got the last input. A key pressed right after the click went to another one, so the mouse, which is still here, reports once more without moving.
        SendInput(1, new MouseInput(), Marshal.SizeOf<MouseInput>());
        return SetForegroundWindow(window);
    }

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

    /// <summary>The pixels on the screen, 4 bytes each: blue, green, red and a spare one. Null while Windows won't show them, like on the lock screen.</summary>
    public static byte[]? Pixels(Area at)
    {
        int w = at.Right - at.Left, h = at.Bottom - at.Top;
        if (w <= 0 || h <= 0) return null;
        nint screen = GetDC(0), memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, w, h), before = SelectObject(memory, bitmap);
        bool copied = BitBlt(memory, 0, 0, w, h, screen, at.Left, at.Top, 0x00CC0020); // SRCCOPY
        SelectObject(memory, before); // GetDIBits wants a bitmap that isn't in use
        var info = new BitmapInfo { Size = Marshal.SizeOf<BitmapInfo>(), Width = w, Height = -h, Planes = 1, Bits = 32 };
        var pixels = new byte[w * h * 4];
        bool read = copied && GetDIBits(memory, bitmap, 0, (uint)h, pixels, ref info, 0) == h;
        DeleteObject(bitmap); DeleteDC(memory); ReleaseDC(0, screen);
        return read ? pixels : null;
    }
}
