using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartSidebar;

/// <summary>How much of the 5-hour and weekly limits is used, as of some moment.</summary>
sealed record Limits(Limits.Window? Five, Limits.Window? Week, DateTimeOffset At)
{
    public const double High = 90;
    static readonly TimeSpan Stale = TimeSpan.FromMinutes(15);

    public readonly record struct Window(double Percent, DateTimeOffset Resets);

    // what LimitsFile saves
    sealed record ClaudeFile([property: JsonPropertyName("five_hour")] ClaudeWindow? Five, [property: JsonPropertyName("seven_day")] ClaudeWindow? Week, [property: JsonPropertyName("at")] double? At);
    sealed record ClaudeWindow([property: JsonPropertyName("used_percentage")] double? Used, [property: JsonPropertyName("resets_at")] double? Resets);

    // a line of a file in ~/.codex/sessions
    sealed record CodexLine([property: JsonPropertyName("timestamp")] DateTimeOffset? Time, [property: JsonPropertyName("payload")] CodexPayload? Payload);
    sealed record CodexPayload([property: JsonPropertyName("rate_limits")] CodexLimits? Limits);
    sealed record CodexLimits([property: JsonPropertyName("primary")] CodexWindow? Primary, [property: JsonPropertyName("secondary")] CodexWindow? Secondary);
    sealed record CodexWindow([property: JsonPropertyName("used_percent")] double? Used, [property: JsonPropertyName("window_minutes")] double? Minutes, [property: JsonPropertyName("resets_at")] double? Resets);

    static T? Read<T>(string json) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(json); }
        catch (JsonException) { return null; } // half written, or something else entirely
    }

    static DateTimeOffset? Time(double? unixSeconds) => unixSeconds is > 0 and < 2.5e11 ? DateTimeOffset.UnixEpoch.AddSeconds(unixSeconds.Value) : null;
    static Window? Make(double? used, double? resets) => used is { } u && Time(resets) is { } r ? new(u, r) : null;

    /// <returns>Null when it's damaged. Without windows none is running.</returns>
    public static Limits? FromClaude(string json)
    {
        if (Read<ClaudeFile>(json) is not { } file || Time(file.At) is not { } at) return null;
        var (five, week) = (Make(file.Five?.Used, file.Five?.Resets), Make(file.Week?.Used, file.Week?.Resets));
        return five == null && week == null && (file.Five ?? file.Week) != null ? null : new(five, week, at);
    }

    /// <summary>Takes the last line that has limits in it.</summary>
    public static Limits? FromCodex(IReadOnlyList<string> lines)
    {
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (!lines[i].Contains("\"rate_limits\"") || Read<CodexLine>(lines[i]) is not { Time: { } at, Payload.Limits: { } limits }) continue;
            Window? Of(double minutes) => new[] { limits.Primary, limits.Secondary }.FirstOrDefault(w => w?.Minutes == minutes) is { } w ? Make(w.Used, w.Resets) : null;
            var (five, week) = (Of(300), Of(10080));
            if (five != null || week != null) return new(five, week, at);
        }
        return null;
    }

    /// <summary>A window that has reset since says nothing anymore. The note is the time left, or the age of old numbers.</summary>
    public Usage Show(DateTimeOffset now)
    {
        double? Percent(Window? w) => w is { } x && x.Resets > now ? x.Percent : null;
        var age = now - At;
        string note = age >= Stale ? $"{Long(age)} old" : Five is { } five && five.Resets > now ? $"{Left(five.Resets - now)} left" : "";
        return new(Percent(Five), Percent(Week), note);
    }

    static string Long(TimeSpan t) => t.TotalDays >= 1 ? $"{(int)t.TotalDays}d" : t.TotalHours >= 1 ? $"{(int)t.TotalHours}h" : $"{(int)t.TotalMinutes}m";
    static string Left(TimeSpan t) => t.TotalHours >= 1 ? $"{(int)t.TotalHours}h {t.Minutes}m" : $"{Math.Max(1, (int)t.TotalMinutes)}m";

    /// <summary>How long until it's worth asking again. More often when a warning is near, but Claude Code gives the same answer for a minute.</summary>
    public static TimeSpan AskAgain(Limits? known, DateTimeOffset now) => TimeSpan.FromSeconds(known?.Five is { Percent: >= 80 and < 100 } five && five.Resets > now ? 75 : 300);

    /// <param name="before">Null when nothing was known, so starting up never warns.</param>
    public static Alert Warning(Limits? before, Limits now, DateTimeOffset time)
    {
        if (before == null || now.Five is not { } five || five.Resets <= time) return Alert.None;
        double was = before.Five is { } old && old.Resets > time ? old.Percent : 0; // none was running, or it has reset since
        return five.Percent >= 100 && was < 100 ? Alert.Out : five.Percent >= High && was < High ? Alert.High : Alert.None;
    }
}
