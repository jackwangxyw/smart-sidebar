using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;

namespace SmartSidebar;

/// <summary>
/// Asks Claude Code for the usage limits. They count for the whole account, so this also notices what's used in Claude's desktop app and on claude.ai, which have no status line.
/// It takes no tokens. Anthropic calls this request experimental, so an answer that looks different counts as none.
/// </summary>
static class ClaudeUsage
{
    public const string NotFound = "Can't find the claude command", SignedOut = "Claude Code isn't signed in to a Claude plan", NoAnswer = "Claude Code didn't tell the usage";
    const string Id = "usage";

    // No settings, so no hooks and plugins, and no MCP servers: they'd only take time.
    static readonly string[] Arguments = ["-p", "--verbose", "--input-format", "stream-json", "--output-format", "stream-json", "--setting-sources", "", "--strict-mcp-config", "--no-session-persistence"];

    /// <param name="home">The user's folder. Its installer puts it in there, but not always on the path.</param>
    /// <param name="path">The PATH variable.</param>
    public static string? Find(string home, string? path) =>
        (from folder in (path ?? "").Split(';').Select(f => f.Trim().Trim('"')).Where(Path.IsPathFullyQualified).Prepend(Path.Combine(home, ".local", "bin"))
         from name in new[] { "claude.exe", "claude.cmd" } // npm makes the second
         select Path.Combine(folder, name)).FirstOrDefault(File.Exists);

    /// <param name="folder">Where to start it.</param>
    /// <returns>The line with the answer. Null if there was none.</returns>
    public static async Task<string?> Ask(string exe, string folder, TimeSpan patience, CancellationToken quit)
    {
        var utf8 = new UTF8Encoding(false);
        var start = new ProcessStartInfo(exe, Arguments)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
            RedirectStandardInput = true, RedirectStandardOutput = true, StandardInputEncoding = utf8, StandardOutputEncoding = utf8,
        };
        foreach (string key in new[] { "ANTHROPIC_API_KEY", "ANTHROPIC_AUTH_TOKEN" }) start.Environment.Remove(key); // it would use that instead of the plan, which has the limits
        Process claude;
        try { claude = Process.Start(start)!; }
        catch (Win32Exception) { return null; } // an update is replacing it right now, or it's damaged

        using var _ = claude;
        using var enough = CancellationTokenSource.CreateLinkedTokenSource(quit);
        using var end = enough.Token.Register(() => Kill(claude)); // that also ends the reading below
        enough.CancelAfter(patience);
        string? answer = null;
        try
        {
            await claude.StandardInput.WriteLineAsync($$$"""{"type":"control_request","request_id":"{{{Id}}}","request":{"subtype":"get_usage","skip_behaviors":true}}""");
            while (answer == null && await claude.StandardOutput.ReadLineAsync() is { } line)
                if (Response(line) is { } response && LimitsFile.Text(response["request_id"]) == Id) answer = line;
            claude.StandardInput.Close(); // it has nothing left to do then
        }
        catch (IOException) { } // it's gone already
        await claude.StandardOutput.ReadToEndAsync();
        await claude.WaitForExitAsync();
        return answer;
    }

    static void Kill(Process claude)
    {
        try { claude.Kill(entireProcessTree: true); }
        catch (Exception e) when (e is Win32Exception or AggregateException) { } // Windows doesn't let us. It ends by itself when we do, its input closes then.
    }

    static JsonObject? Response(string? line) => LimitsFile.Parse(line) is var all && LimitsFile.Text(all["type"]) == "control_response" ? all["response"] as JsonObject : null;

    /// <param name="limits">Like the rate_limits the status line gets. A window that hasn't started isn't in it.</param>
    /// <returns>What went wrong, or null.</returns>
    public static string? Read(string? answer, out JsonObject? limits)
    {
        limits = null;
        if (Response(answer)?["response"] is not JsonObject usage) return NoAnswer;
        if (usage["rate_limits_available"] is JsonValue available && available.TryGetValue(out bool any) && !any) return SignedOut;
        if (usage["rate_limits"] is not JsonObject windows) return NoAnswer;
        var found = new JsonObject();
        foreach (string name in LimitsFile.Windows)
        {
            if (!windows.TryGetPropertyValue(name, out var node)) return NoAnswer;
            if (node == null) continue;
            if (node is not JsonObject window) return NoAnswer;
            if (window["resets_at"] == null) continue;
            // The whole number is rounded up, 99.1 would be 100 and look used up. The status line's is rounded down.
            if ((LimitsFile.Number(window["utilization_precise"]) ?? LimitsFile.Number(window["utilization"]) - 1) is not { } used) return NoAnswer;
            if (!DateTimeOffset.TryParse(LimitsFile.Text(window["resets_at"]), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var resets)) return NoAnswer;
            found[name] = LimitsFile.Window(Math.Max(0, used), Math.Round(resets.ToUnixTimeMilliseconds() / 1000.0)); // the status line has whole seconds
        }
        limits = found;
        return null;
    }
}
