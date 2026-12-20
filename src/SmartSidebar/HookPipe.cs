using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text.Json;

namespace SmartSidebar;

/// <summary>Where Claude Code's hook (this program with --hook) reports to the sidebar that's running. A pipe, so nothing is left lying around when the sidebar isn't running.</summary>
static class HookPipe
{
    public const string Name = "SmartSidebar";
    const int Most = 64 * 1024; // bytes. Real messages are a few hundred.

    /// <param name="input">What Claude Code tells its hooks.</param>
    /// <param name="project">The folder the session started in. The one in the input can be deep inside it.</param>
    /// <param name="claude">Claude Code's process id.</param>
    public static void Send(string name, string input, string? project, string? claude)
    {
        try
        {
            if (JsonSerializer.Deserialize<HookInput>(input) is not { Name: { } happened } hook) return;
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Anonymous);
            pipe.Connect(100);
            pipe.Write(JsonSerializer.SerializeToUtf8Bytes(new { @event = happened, cwd = project ?? hook.Folder, pid = int.TryParse(claude, out int id) ? id : 0 }));
        }
        catch (Exception e) when (e is JsonException or TimeoutException or IOException or UnauthorizedAccessException) { } // no sidebar is running, or it's quitting right now
    }
    sealed record HookInput([property: System.Text.Json.Serialization.JsonPropertyName("hook_event_name")] string? Name, [property: System.Text.Json.Serialization.JsonPropertyName("cwd")] string? Folder);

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
