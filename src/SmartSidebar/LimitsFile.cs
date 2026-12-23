using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SmartSidebar;

/// <summary>
/// The newest usage limits of Claude Code, in a file that the running sidebar watches.
/// Every open session brings the numbers from its own last reply, so an idle one can bring old numbers. The 5-hour window tells which reply is newer: it only goes up, or on to the next one.
/// The week can also go down, a limit reset empties it and leaves its end where it was.
/// After signing in to another account it starts over, and idle sessions that still have the previous account's numbers are known by when those reset.
/// </summary>
static class LimitsFile
{
    public const string Name = "claude-usage.json";
    static readonly string[] Windows = ["five_hour", "seven_day"];

    /// <param name="status">What Claude Code gives its status line.</param>
    /// <param name="account">Null when it isn't known, then it's taken for the same one.</param>
    /// <returns>What has to be in the file now. Null if it's fine as it is.</returns>
    public static string? Merge(string? file, string status, string? account, double now)
    {
        var to = Parse(file);
        string? known = Text(to["account"]);
        account ??= known;
        if (known != null && known != account)
        {
            var previous = new JsonObject();
            foreach (string name in Windows) if (Window(to[name]) is { } w) previous[name] = w.Resets;
            to = new() { ["previous"] = previous };
        }
        to["account"] = account;
        var limits = Parse(status)["rate_limits"] as JsonObject;
        int newer = Window(limits?["five_hour"]) is { } five && Window(to["five_hour"]) is { } last ? five.CompareTo(last) : 0;
        foreach (string name in Windows)
        {
            if (newer < 0 || Window(limits?[name]) is not { } w || Number((to["previous"] as JsonObject)?[name]) == w.Resets) continue;
            if (Window(to[name]) is { } before && (w == before || newer == 0 && w.CompareTo(before) < 0)) continue;
            to[name] = new JsonObject { ["used_percentage"] = w.Used, ["resets_at"] = w.Resets };
            to["at"] = now;
        }
        return JsonNode.DeepEquals(to, Parse(file)) ? null : to.ToJsonString();
    }

    /// <returns>Empty if it isn't there or damaged.</returns>
    public static JsonObject Parse(string? json)
    {
        try { return JsonNode.Parse(json ?? "") as JsonObject ?? []; }
        catch (JsonException) { return []; }
    }
    public static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? text) ? text : null;
    static double? Number(JsonNode? node) => node is JsonValue v && v.TryGetValue(out double number) ? number : null;
    static (double Resets, double Used)? Window(JsonNode? node) => node is JsonObject o && Number(o["used_percentage"]) is { } used && Number(o["resets_at"]) is > 0 and { } resets ? (resets, used) : null;

    public static void Save(string status, string? account)
    {
        string path = Path.Combine(Settings.Data, Name), temporary = $"{path}.{Environment.ProcessId}";
        try
        {
            string? file = File.Exists(path) ? File.ReadAllText(path) : null;
            if (Merge(file, status, account, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0) is not { } to) return;
            Directory.CreateDirectory(Settings.Data);
            File.WriteAllText(temporary, to);
            File.Move(temporary, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { File.Delete(temporary); } // somebody has it open right now, the next reply brings new numbers
    }
}
