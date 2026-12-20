using System.Diagnostics;
using SharpGen.Runtime;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;

namespace WindowTest;

/// <summary>
/// Records every frame Windows really put on one monitor, through desktop duplication.
/// This counts what reached the screen, whatever the app believes it drew.
/// </summary>
sealed class PresentLog : IDisposable
{
    readonly ID3D11Device device;
    readonly IDXGIOutputDuplication duplication;
    readonly Thread thread;
    volatile bool stop;
    public readonly List<(long Time, int Frames)> Presents = new(1 << 18);
    public Exception? Failure;

    public PresentLog(int left, int top)
    {
        using var factory = DXGI.CreateDXGIFactory1<IDXGIFactory1>();
        for (uint a = 0; factory.EnumAdapters1(a, out var adapter).Success; a++)
            for (uint o = 0; adapter.EnumOutputs(o, out var output).Success; o++)
            {
                var at = output.Description.DesktopCoordinates;
                if (at.Left != left || at.Top != top) continue;
                D3D11.D3D11CreateDevice(adapter, DriverType.Unknown, DeviceCreationFlags.None, null!, out device!).CheckError();
                duplication = output.QueryInterface<IDXGIOutput1>().DuplicateOutput(device);
                thread = new(Run) { IsBackground = true };
                thread.Start();
                return;
            }
        throw new InvalidOperationException($"No output at {left},{top}");
    }

    void Run()
    {
        try
        {
            while (!stop)
            {
                var result = duplication.AcquireNextFrame(50, out var info, out var resource);
                if (result == Vortice.DXGI.ResultCode.WaitTimeout) continue;
                result.CheckError();
                resource.Dispose();
                if (info.LastPresentTime != 0) Presents.Add((info.LastPresentTime, (int)info.AccumulatedFrames)); // 0 = only the mouse moved
                duplication.ReleaseFrame().CheckError();
            }
        }
        catch (Exception e) { Failure = e; }
    }

    public void Dispose() { stop = true; thread.Join(); duplication.Dispose(); device.Dispose(); }
}
