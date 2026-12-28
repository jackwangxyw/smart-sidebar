using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SmartSidebar;

/// <summary>Where Claude Code's hook (this program with --hook) reports to the sidebar that's running. A pipe, so nothing is left lying around when the sidebar isn't running.</summary>
static class HookPipe
{
    public static readonly string Name = "SmartSidebar " + Environment.UserName; // pipes are shared by everybody who is signed in on this PC
    const int Most = 64 * 1024; // bytes. Real messages are a few hundred.

    /// <param name="input">What Claude Code tells its hooks.</param>
    /// <param name="project">The folder the session started in. The one in the input can be deep inside it.</param>
    /// <param name="claude">Claude Code's process id.</param>
    /// <param name="editor">The folder that's open in the editor it runs in.</param>
    public static void Send(string name, string input, string? project, string? claude, string? editor = null)
    {
        try
        {
            if (JsonNode.Parse(input) is not JsonObject hook || hook["hook_event_name"] == null) return;
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, PipeOptions.None, TokenImpersonationLevel.Anonymous);
            pipe.Connect(100);
            var message = new JsonObject { ["event"] = hook["hook_event_name"]!.DeepClone(), ["cwd"] = project ?? hook["cwd"]?.DeepClone(), ["pid"] = int.TryParse(claude, out int id) ? id : 0, ["editor"] = editor };
            pipe.Write(Encoding.UTF8.GetBytes(message.ToJsonString()));
        }
        catch (Exception e) when (e is JsonException or TimeoutException or IOException or UnauthorizedAccessException) { } // no sidebar is running, or it's quitting right now
    }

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
                slow.CancelAfter(2000); // a hook that hangs mustn't block the next one
                var bytes = new byte[Most];
                int length = await pipe.ReadAtLeastAsync(bytes, Most, throwOnEndOfStream: false, slow.Token);
                if (ClaudeEvent.Parse(System.Text.Encoding.UTF8.GetString(bytes, 0, length)) is { } e) heard(e);
            }
            catch (Exception e) when (e is IOException or OperationCanceledException) { } // it hung up halfway, took too long, or we're quitting
        }
    }
}
