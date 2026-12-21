using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SmartSidebar;

/// <summary>An app's own volume in the Windows mixer, on the default output.</summary>
static class MixerVolume
{
    /// <summary>2% a wheel notch.</summary>
    public static double Step(double volume, double notches) => Math.Clamp(volume + notches * 0.02, 0, 1);

    /// <summary>Every session of these processes. The volume of the first, null when there is none.</summary>
    public static double? Get(string process) => Sessions(process).Select(v => { v.GetMasterVolume(out float f); return (double?)f; }).FirstOrDefault();

    /// <summary>Sets every session of these processes. False when there is none.</summary>
    public static bool Set(string process, double volume)
    {
        bool any = false;
        foreach (var v in Sessions(process)) { var none = Guid.Empty; v.SetMasterVolume((float)volume, ref none); any = true; }
        return any;
    }

    static IEnumerable<ISimpleAudioVolume> Sessions(string process)
    {
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        if (enumerator.GetDefaultAudioEndpoint(0, 1, out var device) != 0) yield break; // render, multimedia: no output at all
        var iid = typeof(IAudioSessionManager2).GUID;
        Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23, 0, out object o)); // CLSCTX_ALL
        ((IAudioSessionManager2)o).GetSessionEnumerator(out var sessions);
        sessions.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            sessions.GetSession(i, out var control);
            var c2 = (IAudioSessionControl2)control;
            c2.GetProcessId(out uint pid);
            if (pid != 0 && Name(pid) is { } name && name.Equals(process, StringComparison.OrdinalIgnoreCase)) yield return (ISimpleAudioVolume)control;
        }
    }

    static string? Name(uint pid)
    {
        try { using var p = Process.GetProcessById((int)pid); return p.ProcessName; }
        catch (ArgumentException) { return null; } // it just ended
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int flow, int state, out nint devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object o);
    }

    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        int GetAudioSessionControl(nint guid, int flags, out nint control);
        int GetSimpleAudioVolume(nint guid, int flags, out nint volume);
        void GetSessionEnumerator(out IAudioSessionEnumerator sessions);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        void GetCount(out int count);
        void GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        int GetState(out int state); int GetDisplayName(out nint name); int SetDisplayName(nint name, nint context);
        int GetIconPath(out nint path); int SetIconPath(nint path, nint context); int GetGroupingParam(out Guid g); int SetGroupingParam(nint g, nint context);
        int RegisterAudioSessionNotification(nint client); int UnregisterAudioSessionNotification(nint client);
        int GetSessionIdentifier(out nint id); int GetSessionInstanceIdentifier(out nint id);
        void GetProcessId(out uint pid);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        void SetMasterVolume(float level, ref Guid context);
        void GetMasterVolume(out float level);
    }
}
