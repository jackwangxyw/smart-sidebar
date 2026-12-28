using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartSidebar;

/// <summary>What Claude Code's hook sends, see HookPipe.Send.</summary>
/// <param name="Done">Claude finished. Otherwise it wants something, like permission.</param>
/// <param name="Folder">Where that session works.</param>
/// <param name="Process">Claude Code's process id, 0 = unknown. For a background session the one that shows it.</param>
/// <param name="Editor">The folder that's open in the editor it runs in, null = unknown. It can be another one than the session's.</param>
sealed record ClaudeEvent(bool Done, string Folder, int Process, string? Editor = null)
{
    sealed record Message([property: JsonPropertyName("event")] string? Event, [property: JsonPropertyName("cwd")] string? Folder, [property: JsonPropertyName("pid")] int? Process, [property: JsonPropertyName("editor")] string? Editor);

    public static ClaudeEvent? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Message>(json) is { Event: "Stop" or "Notification" } m ? new(m.Event == "Stop", m.Folder ?? "", m.Process ?? 0, m.Editor) : null;
        }
        catch (JsonException) { return null; }
    }

    public string Text
    {
        get
        {
            string place = Files.FolderName(Folder);
            return (Done ? "Finished" : "Needs you") + (place.Length > 0 ? " in " + place : "");
        }
    }
}
