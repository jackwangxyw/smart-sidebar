using System.IO;
using System.IO.Pipes;

namespace SmartSidebar;

/// <summary>Where the Claude Code hook script reports. A pipe, so nothing is left lying around when the sidebar isn't running.</summary>
static class HookPipe
{
    public const string Name = "SmartSidebar";
    const int Most = 64 * 1024; // bytes. Real messages are a few hundred.

    /// <param name="heard">Called on the thread this was started on.</param>
    public static async Task Listen(string name, Action<ClaudeEvent> heard, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            using var pipe = new NamedPipeServerStream(name, PipeDirection.In, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try
            {
                await pipe.WaitForConnectionAsync(stop);
                using var slow = CancellationTokenSource.CreateLinkedTokenSource(stop);
                slow.CancelAfter(2000); // a script that hangs mustn't block the next one
                var bytes = new byte[Most];
                int length = await pipe.ReadAtLeastAsync(bytes, Most, throwOnEndOfStream: false, slow.Token);
                if (ClaudeEvent.Parse(System.Text.Encoding.UTF8.GetString(bytes, 0, length)) is { } e) heard(e);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException) { } // it hung up halfway, took too long, or we're quitting
        }
    }
}
