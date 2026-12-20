using System.ComponentModel;
using System.Runtime.InteropServices;

namespace SmartSidebar;

/// <summary>How busy CPU, RAM and GPU are, in percent.</summary>
sealed class Load : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct MemoryStatus { public int Size; public uint Percent; public ulong A, B, C, D, E, F, G; }
    [StructLayout(LayoutKind.Sequential)] struct CounterItem { public nint Name; public uint Status; public double Value; }
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true)] static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhOpenQueryW(string? source, nint data, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern uint PdhAddEnglishCounterW(nint query, string path, nint data, out nint counter);
    [DllImport("pdh.dll")] static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")] static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref int bytes, out int count, nint items);
    [DllImport("pdh.dll")] static extern uint PdhCloseQuery(nint query);
    const uint AsDouble = 0x200, MoreData = 0x800007D2, NoData = 0x800007D5, NoInstance = 0x800007D1, BadData = 0xC0000BC6, NoObject = 0xC0000BB8;

    readonly nint query, gpu;
    long idle, kernel, user;

    public Load()
    {
        Check(PdhOpenQueryW(null, 0, out query));
        uint added = PdhAddEnglishCounterW(query, @"\GPU Engine(*)\Utilization Percentage", 0, out gpu);
        if (added == NoObject) gpu = 0; // a PC without a GPU driver that counts
        else Check(added);
        Begin();
    }

    static void Check(uint result) { if (result != 0) throw new Win32Exception((int)result, $"Windows' performance counters failed with 0x{result:X8}"); }

    /// <summary>The numbers are averages since this, or since the last <see cref="Read"/>.</summary>
    public void Begin()
    {
        if (!GetSystemTimes(out idle, out kernel, out user)) throw new Win32Exception();
        PdhCollectQueryData(query); // says "no data" when no program uses the GPU, which Read turns into 0
    }

    public (double Cpu, double Ram, double Gpu) Read()
    {
        var (i, k, u) = (idle, kernel, user);
        Begin();
        var memory = new MemoryStatus { Size = Marshal.SizeOf<MemoryStatus>() };
        if (!GlobalMemoryStatusEx(ref memory)) throw new Win32Exception();
        return (Busy(idle - i, kernel - k, user - u), memory.Percent, gpu == 0 ? 0 : BusiestEngine(Counters()));
    }

    List<(string, double)> Counters()
    {
        var all = new List<(string, double)>();
        int bytes = 0;
        uint result = PdhGetFormattedCounterArrayW(gpu, AsDouble, ref bytes, out _, 0);
        if (result is NoData or NoInstance or BadData or 0) return all;
        if (result != MoreData) Check(result);
        nint buffer = Marshal.AllocHGlobal(bytes);
        try
        {
            result = PdhGetFormattedCounterArrayW(gpu, AsDouble, ref bytes, out int count, buffer);
            if (result is NoData or NoInstance or BadData) return all;
            Check(result);
            int size = Marshal.SizeOf<CounterItem>();
            for (int n = 0; n < count; n++)
            {
                var item = Marshal.PtrToStructure<CounterItem>(buffer + n * size);
                if (item.Status is 0 or 1) all.Add((Marshal.PtrToStringUni(item.Name) ?? "", item.Value));
            }
            return all;
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    /// <summary>The way Task Manager counts it: each engine's load is the sum of all processes on it, and the busiest one is the GPU's.</summary>
    /// <param name="counters">Named like pid_1234_luid_0x00000000_0x0000D1B0_phys_0_eng_0_engtype_3D.</param>
    public static double BusiestEngine(IEnumerable<(string Name, double Percent)> counters)
    {
        var engines = new Dictionary<string, double>();
        foreach (var (name, percent) in counters)
        {
            int from = name.IndexOf("_luid_", StringComparison.Ordinal), to = name.IndexOf("_engtype_", StringComparison.Ordinal);
            if (from < 0 || to < from || !(percent > 0)) continue;
            string engine = name[from..to];
            engines[engine] = engines.GetValueOrDefault(engine) + percent;
        }
        return engines.Count == 0 ? 0 : Math.Min(100, engines.Values.Max());
    }

    /// <param name="kernel">Includes the idle time, that's how Windows counts it.</param>
    public static double Busy(long idle, long kernel, long user) => kernel + user <= 0 ? 0 : Math.Clamp(100.0 * (kernel + user - idle) / (kernel + user), 0, 100);

    public void Dispose() => PdhCloseQuery(query);
}
