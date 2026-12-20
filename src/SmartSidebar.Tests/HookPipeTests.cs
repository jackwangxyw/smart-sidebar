using System.IO.Pipes;
using System.Text;

namespace SmartSidebar.Tests;

public sealed class HookPipeTests
{
    static async Task Send(string name, byte[] bytes)
    {
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out);
        await pipe.ConnectAsync(2000);
        await pipe.WriteAsync(bytes);
    }

    [Fact]
    public async Task Hears_messages_and_survives_garbage()
    {
        string name = "SmartSidebarTest" + Guid.NewGuid();
        using var stop = new CancellationTokenSource();
        var heard = new List<ClaudeEvent>();
        var listening = HookPipe.Listen(name, heard.Add, stop.Token);
        await Send(name, []);
        await Send(name, "what"u8.ToArray());
        await Send(name, [0xff, 0xfe, 0x00, 0x80]);
        await Send(name, Encoding.UTF8.GetBytes("""{"event":"Stop","cwd":"C:\\b\u00fccher","pid":7}"""));
        await Send(name, Encoding.UTF8.GetBytes("""{"event":"Notification","cwd":"C:\\x"}"""));
        for (int i = 0; i < 100 && heard.Count < 2; i++) await Task.Delay(20);
        Assert.Equal([new(true, "C:\\b\u00fccher", 7), new(false, @"C:\x", 0)], heard);
        stop.Cancel();
        await listening;
    }

    [Fact]
    public async Task One_that_hangs_doesnt_block_the_next()
    {
        string name = "SmartSidebarTest" + Guid.NewGuid();
        using var stop = new CancellationTokenSource();
        var heard = new List<ClaudeEvent>();
        var listening = HookPipe.Listen(name, heard.Add, stop.Token);
        using var stuck = new NamedPipeClientStream(".", name, PipeDirection.Out);
        await stuck.ConnectAsync(2000);
        using var next = new NamedPipeClientStream(".", name, PipeDirection.Out);
        await next.ConnectAsync(5000);
        await next.WriteAsync("""{"event":"Stop"}"""u8.ToArray());
        next.Dispose();
        for (int i = 0; i < 200 && heard.Count < 1; i++) await Task.Delay(20);
        Assert.Single(heard);
        stop.Cancel();
        await listening;
    }
}
