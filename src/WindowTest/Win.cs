using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media.Imaging;

namespace WindowTest;

/// <summary>The Windows calls the tests need: simulated input, screen pictures, virtual desktops.</summary>
static class Win
{
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int X, Y; public uint Data, Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)] struct KeyInput { public ushort Key, Scan; public uint Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Explicit)] struct Input { [FieldOffset(0)] public int Type; [FieldOffset(8)] public MouseInput Mouse; [FieldOffset(8)] public KeyInput Key; }

    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, Input[] inputs, int size);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point p);
    [DllImport("user32.dll")] public static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(nint w);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowW(string? cls, string title);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint w, out uint pid);
    [DllImport("user32.dll")] public static extern bool PostMessageW(nint w, uint msg, nint a, nint b);
    [DllImport("user32.dll")] static extern nint WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern nint GetDC(nint w);
    delegate bool EachWindow(nint w, nint data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow each, nint data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowTextW(nint w, System.Text.StringBuilder text, int length);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint w);
    [DllImport("user32.dll")] static extern nint GetAncestor(nint w, uint which);
    [DllImport("user32.dll")] static extern int ReleaseDC(nint w, nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleBitmap(nint dc, int w, int h);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint o);
    [DllImport("gdi32.dll")] static extern bool BitBlt(nint to, int x, int y, int w, int h, nint from, int sx, int sy, uint op);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(nint w, int attribute, out int value, int size);
    [DllImport("kernel32.dll")] public static extern uint SetThreadExecutionState(uint flags);
    [DllImport("user32.dll")] public static extern int GetGuiResources(nint process, int kind);
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);

    static Point? expected; // where this program last put the mouse

    static void Send(params Input[] inputs)
    {
        if (SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>()) != inputs.Length) throw new Win32Exception();
    }

    /// <summary>Stops the whole test if somebody else moved the mouse, so it never fights a person for it.</summary>
    public static void CheckAlone()
    {
        if (!GetCursorPos(out var p)) throw new InvalidOperationException("Can't read the mouse, is the PC locked?");
        if (expected is { } e && Math.Abs(e.X - p.X) + Math.Abs(e.Y - p.Y) > 4)
            throw new InvalidOperationException($"Mouse is at {p.X},{p.Y} but was left at {e.X},{e.Y}. Someone is using it.");
    }

    public static void GetWindowText(nint w, out string title) { var text = new System.Text.StringBuilder(300); GetWindowTextW(w, text, 300); title = text.ToString(); }

    public static void MoveTo(double x, double y)
    {
        CheckAlone();
        int left = GetSystemMetrics(76), top = GetSystemMetrics(77), w = GetSystemMetrics(78), h = GetSystemMetrics(79);
        var to = new Point { X = (int)Math.Round(x), Y = (int)Math.Round(y) };
        Send(new Input { Mouse = new() { X = (int)Math.Ceiling((to.X - left) * 65536.0 / w), Y = (int)Math.Ceiling((to.Y - top) * 65536.0 / h), Flags = 0x1 | 0x8000 | 0x4000 } });
        expected = to;
    }

    public static nint WindowAt(int x, int y) => WindowFromPoint(new() { X = x, Y = y });
    public static bool IsUnderMouse(nint w) => GetCursorPos(out var p) && WindowFromPoint(p) == w;

    static bool held;
    public static void Press() { held = true; Send(new Input { Mouse = new() { Flags = 0x2 } }); }
    public static void Release() { if (held) Send(new Input { Mouse = new() { Flags = 0x4 } }); held = false; }
    public static void Scroll(int notches) => Send(new Input { Mouse = new() { Flags = 0x800, Data = (uint)(notches * 120) } });
    public static void Click() => Send(new Input { Mouse = new() { Flags = 0x2 } }, new Input { Mouse = new() { Flags = 0x4 } });

    public static void Type(char c) => Send(
        new Input { Type = 1, Key = new() { Scan = c, Flags = 0x4 } },
        new Input { Type = 1, Key = new() { Scan = c, Flags = 0x4 | 0x2 } });

    public static void Chord(params ushort[] keys) => Send([
        .. keys.Select(k => new Input { Type = 1, Key = new() { Key = k, Flags = Extended(k) } }),
        .. keys.Reverse().Select(k => new Input { Type = 1, Key = new() { Key = k, Flags = Extended(k) | 0x2 } })]);
    static uint Extended(ushort key) => key is 0x25 or 0x27 or 0x5B ? 1u : 0u; // arrows and the Windows key

    public static nint WindowOf(Process p, string title)
    {
        for (int i = 0; i < 100; i++, Thread.Sleep(100))
        {
            nint w = FindWindowW(null, title);
            if (w == 0) continue;
            GetWindowThreadProcessId(w, out uint pid);
            if (pid == p.Id) return w;
        }
        throw new InvalidOperationException($"No window called {title}");
    }

    public static nint FindTitled(string part)
    {
        nint found = 0;
        EnumWindows((w, _) => { var t = new System.Text.StringBuilder(300); GetWindowTextW(w, t, 300); if (IsWindowVisible(w) && t.ToString().Contains(part)) found = w; return found == 0; }, 0);
        return found;
    }
    /// <summary>Whether what's under the mouse is this window or a part of it.</summary>
    public static bool Belongs(nint w) => GetCursorPos(out var p) && GetAncestor(WindowFromPoint(p), 2) == w;

    public static bool Cloaked(nint w)
    {
        Marshal.ThrowExceptionForHR(DwmGetWindowAttribute(w, 14, out int cloaked, 4));
        return cloaked != 0;
    }

    public static BitmapSource Picture(int x, int y, int w, int h)
    {
        nint screen = GetDC(0), dc = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, w, h), old = SelectObject(dc, bitmap);
        try
        {
            if (!BitBlt(dc, 0, 0, w, h, screen, x, y, 0x00CC0020)) throw new Win32Exception();
            return System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
        }
        finally { SelectObject(dc, old); DeleteObject(bitmap); DeleteDC(dc); ReleaseDC(0, screen); }
    }

    // ---- virtual desktops: the documented manager, plus the list Explorer keeps in the registry ----
    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IVirtualDesktopManager
    {
        bool IsWindowOnCurrentVirtualDesktop(nint window);
        Guid GetWindowDesktopId(nint window);
        void MoveWindowToDesktop(nint window, in Guid desktop);
    }
    public static IVirtualDesktopManager Desktops() =>
        (IVirtualDesktopManager)Activator.CreateInstance(System.Type.GetTypeFromCLSID(new("aa509086-5ca9-4c25-8f95-589d3c07b48a"))!)!;

    const string DesktopKey = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\VirtualDesktops";
    public static Guid CurrentDesktop => new((byte[])Microsoft.Win32.Registry.GetValue(DesktopKey, "CurrentVirtualDesktop", null)!);
    public static Guid[] AllDesktops => [.. ((byte[])Microsoft.Win32.Registry.GetValue(DesktopKey, "VirtualDesktopIDs", null)!).Chunk(16).Select(b => new Guid(b))];

    public static void SwitchTo(Guid desktop)
    {
        for (int tries = 0; CurrentDesktop != desktop; tries++)
        {
            if (tries > 12) throw new InvalidOperationException("Can't switch to the desktop");
            var all = AllDesktops;
            bool right = Array.IndexOf(all, desktop) > Array.IndexOf(all, CurrentDesktop);
            Chord(0x5B, 0x11, right ? (ushort)0x27 : (ushort)0x25); // Windows + Ctrl + arrow
            Thread.Sleep(900);
        }
    }
}
