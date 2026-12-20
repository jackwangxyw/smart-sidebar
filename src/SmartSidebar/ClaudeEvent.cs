using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartSidebar;

/// <summary>What the hook script ~/.claude/scripts/notify-toast.ps1 sends.</summary>
/// <param name="Done">Claude finished. Otherwise it wants something, like permission.</param>
/// <param name="Folder">Where that session works.</param>
/// <param name="Process">Claude Code's process id, 0 = unknown.</param>
sealed record ClaudeEvent(bool Done, string Folder, int Process)
{
    sealed record Message([property: JsonPropertyName("event")] string? Event, [property: JsonPropertyName("cwd")] string? Folder, [property: JsonPropertyName("pid")] int? Process);

    public static ClaudeEvent? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Message>(json) is { Event: "Stop" or "Notification" } m ? new(m.Event == "Stop", m.Folder ?? "", m.Process ?? 0) : null;
        }
        catch (JsonException) { return null; }
    }

    public string Text
    {
        get
        {
            string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(Folder)), place = name.Length > 0 ? name : Folder;
            return (Done ? "Finished" : "Needs you") + (place.Length > 0 ? " in " + place : "");
        }
    }
}
