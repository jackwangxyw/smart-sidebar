using System.IO;
using System.Runtime.InteropServices;

namespace SmartSidebar;

/// <summary>An app's own volume in the Windows mixer, on every output it plays on.</summary>
static class MixerVolume
{
    /// <summary>2% a wheel notch.</summary>
    public static double Step(double volume, double notches) => Math.Clamp(volume + notches * 0.02, 0, 1);

    /// <summary>The volume of the process's playing session, null when it has none.</summary>
    public static double? Get(string process) => Turn(Named(process), null);

    /// <summary>Sets every session of the process. False when it has none.</summary>
    public static bool Set(string process, double volume) => Turn(Named(process), _ => volume) != null;

    /// <summary>Whether a process has this name, without .exe.</summary>
    public static Func<int, bool> Named(string process) => pid => process.Equals(Path.GetFileNameWithoutExtension(Native.PathOf(pid)), StringComparison.OrdinalIgnoreCase);

    /// <summary>The one to show of the sessions' volumes: the playing one's, else the first.</summary>
    public static double? Shown(IReadOnlyList<(bool Playing, double Volume)> sessions) =>
        sessions.Count == 0 ? null : sessions.FirstOrDefault(s => s.Playing, sessions[0]).Volume;

    /// <summary>The audio calls fail like this when an output goes away or misbehaves, or the audio service restarts.</summary>
    public static bool Expected(Exception e) => e is COMException or InvalidCastException or ArgumentException or UnauthorizedAccessException;

    /// <summary>Every session of the app gets <paramref name="change"/> of its own volume. An output that fails is left out.</summary>
    /// <param name="mine">Whether a process belongs to the app.</param>
    /// <returns>The new volume to show, null when the app has no session.</returns>
    public static double? Turn(Func<int, bool> mine, Func<double, double>? change)
    {
        var com = new List<object> { new MMDeviceEnumerator() };
        try
        {
            ((IMMDeviceEnumerator)com[0]).EnumAudioEndpoints(0, 1, out var devices); // outputs that are active, it may play on any of them
            com.Add(devices);
            devices.GetCount(out int count);
            var found = new List<(bool, double)>();
            var iid = typeof(IAudioSessionManager2).GUID;
            for (int d = 0; d < count; d++)
            {
                try
                {
                    devices.Item(d, out var device);
                    com.Add(device);
                    Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23, 0, out object manager)); // CLSCTX_ALL
                    com.Add(manager);
                    ((IAudioSessionManager2)manager).GetSessionEnumerator(out var sessions);
                    com.Add(sessions);
                    sessions.GetCount(out int many);
                    for (int i = 0; i < many; i++)
                    {
                        try
                        {
                            sessions.GetSession(i, out var session);
                            com.Add(session);
                            var control = (IAudioSessionControl2)session;
                            control.GetProcessId(out uint pid);
                            if (pid == 0 || !mine((int)pid)) continue;
                            var volume = (ISimpleAudioVolume)session;
                            control.GetState(out int state); // before the change, so a session that was changed is always counted
                            volume.GetMasterVolume(out float now);
                            double to = change?.Invoke(now) ?? now;
                            if (change != null) { var none = Guid.Empty; volume.SetMasterVolume((float)to, ref none); }
                            found.Add((state == 1, to)); // AudioSessionStateActive
                        }
                        catch (Exception e) when (Expected(e)) { } // a session that went away: the rest still change
                    }
                }
                catch (Exception e) when (Expected(e)) { } // an output that went away: the others still change
            }
            return Shown(found);
        }
        finally { foreach (var o in com) Marshal.ReleaseComObject(o); }
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int state, out IMMDeviceCollection devices);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceCollection
    {
        void GetCount(out int count);
        void Item(int index, out IMMDevice device);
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
        void GetState(out int state); int GetDisplayName(out nint name); int SetDisplayName(nint name, nint context);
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
