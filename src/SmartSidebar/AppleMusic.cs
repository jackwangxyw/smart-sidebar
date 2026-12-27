using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SmartSidebar;

/// <summary>Where Apple Music does things its own way.</summary>
static class AppleMusic
{
    public static bool Is(string player) => player.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase);

    /// <summary>Apple Music puts both in the artist, with a long dash in between.</summary>
    public static (string Artist, string Album) Split(string both)
    {
        int dash = both.IndexOf(" \u2014 ", StringComparison.Ordinal);
        return dash < 0 ? (both, "") : (both[..dash], both[(dash + 3)..]);
    }

    /// <summary>It ignores Windows' seek command, so this moves the progress slider in its window. That also works while it's minimized or on another virtual desktop.</summary>
    /// <returns>False when there was no slider to move.</returns>
    public static bool MoveSlider(double to)
    {
        foreach (var process in Process.GetProcessesByName("AppleMusic"))
            using (process)
            {
                if (process.MainWindowHandle == 0) continue;
                // On another desktop the window itself says it's empty, the one inside it that has the content doesn't.
                nint content = FindWindowExW(process.MainWindowHandle, 0, "Microsoft.UI.Content.DesktopChildSiteBridge", null);
                if (content == 0) continue;
                try { if (MoveSlider(content, "LCDScrubber", to)) return true; }
                catch (Exception e) when (e is COMException or TimeoutException) { } // Apple Music is closing, hangs, or is between two tracks
            }
        return false;
    }

    /// <summary>Not through .NET's own classes for this: they always bring the window to the front first, and Windows then switches to its desktop.</summary>
    internal static bool MoveSlider(nint window, string id, double to)
    {
        var automation = (IUIAutomation2)new CUIAutomation8();
        automation.PutAutoSetFocus(false);
        automation.ElementFromHandle(window, out var root);
        automation.CreatePropertyCondition(30011, id, out object named); // UIA_AutomationIdPropertyId
        root.FindFirst(4, named, out var slider); // TreeScope_Descendants
        if (slider == null) return false;
        slider.GetCurrentPattern(10003, out object? pattern); // UIA_RangeValuePatternId
        if (pattern is not IUIAutomationRangeValuePattern range) return false;
        range.GetMinimum(out double least);
        range.GetMaximum(out double most);
        range.SetValue(Math.Clamp(to, least, most));
        return true;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string type, string? title);

    // Only what's used has its real name, the others keep the order.
    [ComImport, Guid("e22ad333-b25f-460c-83d0-0581107395c9")] class CUIAutomation8 { }

    [ComImport, Guid("34723aff-0c9d-49d0-9896-7ab52df8cd8a"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomation2
    {
        void A0(); void A1(); void A2();
        void ElementFromHandle(nint window, out IUIAutomationElement element);
        void A4(); void A5(); void A6(); void A7(); void A8(); void A9(); void A10(); void A11(); void A12(); void A13(); void A14(); void A15(); void A16(); void A17(); void A18(); void A19();
        void CreatePropertyCondition(int property, [MarshalAs(UnmanagedType.Struct)] object value, [MarshalAs(UnmanagedType.IUnknown)] out object condition);
        void A21(); void A22(); void A23(); void A24(); void A25(); void A26(); void A27(); void A28(); void A29(); void A30(); void A31(); void A32(); void A33(); void A34(); void A35(); void A36(); void A37();
        void A38(); void A39(); void A40(); void A41(); void A42(); void A43(); void A44(); void A45(); void A46(); void A47(); void A48(); void A49(); void A50(); void A51(); void A52(); void A53(); void A54();
        void GetAutoSetFocus([MarshalAs(UnmanagedType.Bool)] out bool on);
        void PutAutoSetFocus([MarshalAs(UnmanagedType.Bool)] bool on);
    }

    [ComImport, Guid("d22108aa-8ac5-49a5-837b-37bbb3d7591e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationElement
    {
        void A0(); void A1();
        void FindFirst(int scope, [MarshalAs(UnmanagedType.IUnknown)] object condition, out IUIAutomationElement? found);
        void A3(); void A4(); void A5(); void A6(); void A7(); void A8(); void A9(); void A10(); void A11(); void A12();
        void GetCurrentPattern(int pattern, [MarshalAs(UnmanagedType.IUnknown)] out object? o);
    }

    [ComImport, Guid("59213f4f-7346-49e5-b120-80555987a148"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IUIAutomationRangeValuePattern
    {
        void SetValue(double value);
        void GetValue(out double value);
        void A2();
        void GetMaximum(out double value);
        void GetMinimum(out double value);
    }
}
