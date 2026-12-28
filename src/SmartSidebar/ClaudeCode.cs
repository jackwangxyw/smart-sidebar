using System.Diagnostics;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Win32;
using static SmartSidebar.LimitsFile;

namespace SmartSidebar;

/// <summary>
/// Claude Code's settings start this program for its messages (--hook) and as its status line (--statusline), which gets the usage limits with every reply.
/// There can be just one status line, so the one that was there before is remembered and still shown.
/// </summary>
static class ClaudeCode
{
    const string Exe = "SmartSidebar.exe";
    static string? Moved => Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } at ? at : null;
    static string Folder => Moved ?? Path.Combine(Home, ".claude");
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string SettingsPath => Path.Combine(Folder, "settings.json");
    static string BeforePath => Path.Combine(Settings.Data, "statusline-before.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // ---------- the settings as text ----------

    /// <param name="before">The status line it replaced. Null if there was none, or just this one.</param>
    /// <exception cref="FormatException">The settings aren't what they should be, so better not touch them.</exception>
    public static string Connect(string settings, string exe, out string? before)
    {
        var all = Parse(settings);
        RemoveHooks(all);
        var old = all["statusLine"] as JsonObject;
        before = old == null || IsOurs(old) ? null : old.ToJsonString(Json);

        string path = exe.Replace('\\', '/');
        var line = old?.DeepClone().AsObject() ?? [];
        line["type"] = "command";
        line["command"] = Command(path);
        all["statusLine"] = line;

        var hooks = all["hooks"] as JsonObject;
        if (hooks == null) all["hooks"] = hooks = [];
        foreach (var (name, matcher) in new[] { ("Stop", null), ("Notification", "permission_prompt|elicitation_dialog|elicitation_url_dialog") })
        {
            var group = new JsonObject();
            if (matcher != null) group["matcher"] = matcher;
            group["hooks"] = new JsonArray(new JsonObject { ["type"] = "command", ["command"] = path, ["args"] = new JsonArray("--hook"), ["timeout"] = 15, ["async"] = true });
            if (hooks[name] is not JsonArray groups) hooks[name] = groups = [];
            groups.Add((JsonNode)group);
        }
        return all.ToJsonString(Json);
    }

    /// <param name="before">What <see cref="Connect(string, string, out string?)"/> replaced.</param>
    /// <exception cref="FormatException"/>
    public static string Disconnect(string settings, string? before)
    {
        var all = Parse(settings);
        RemoveHooks(all);
        if (all["statusLine"] is JsonObject line && IsOurs(line))
        {
            if (before != null) all["statusLine"] = JsonNode.Parse(before); else all.Remove("statusLine");
        }
        return all.ToJsonString(Json);
    }

    public static bool Connected(string settings, string exe)
    {
        try
        {
            string path = exe.Replace('\\', '/');
            var all = Parse(settings);
            return Text((all["statusLine"] as JsonObject)?["command"]) == Command(path) && OurHooks(all).Count(h => Text(h["command"]) == path) == 2;
        }
        catch (FormatException) { return false; }
    }

    // With the quote after the drive it starts in Git Bash and in PowerShell, which would take a text in quotes for just a text.
    static string Command(string path) => $"{path[..3]}\"{path[3..]}\" --statusline";

    static JsonObject Parse(string settings)
    {
        try
        {
            var all = JsonNode.Parse(settings, documentOptions: new() { AllowDuplicateProperties = false }) as JsonObject ?? throw new FormatException();
            if (all["hooks"] is { } hooks && (hooks is not JsonObject events || events.Any(e => e.Value is not JsonArray))) throw new FormatException();
            return all;
        }
        catch (JsonException e) { throw new FormatException(null, e); }
    }

    static IEnumerable<JsonObject> OurHooks(JsonObject all) =>
        from e in all["hooks"] as JsonObject ?? []
        from g in e.Value!.AsArray().OfType<JsonObject>()
        from h in (g["hooks"] as JsonArray ?? []).OfType<JsonObject>()
        where Text(h["command"]) is { } command && Path.GetFileName(command).Equals(Exe, StringComparison.OrdinalIgnoreCase) && h["args"] is JsonArray { Count: 1 } args && Text(args[0]) == "--hook"
        select h;

    static void RemoveHooks(JsonObject all)
    {
        foreach (var hook in OurHooks(all).ToList())
        {
            var list = hook.Parent!.AsArray();
            list.Remove(hook);
            if (list.Count == 0) list.Parent!.Parent!.AsArray().Remove(list.Parent);
        }
        if (all["hooks"] is not JsonObject hooks) return;
        foreach (string empty in hooks.Where(e => e.Value!.AsArray().Count == 0).Select(e => e.Key).ToList()) hooks.Remove(empty);
        if (hooks.Count == 0) all.Remove("hooks");
    }

    // Any copy of this program.
    static bool IsOurs(JsonObject line) => Text(line["command"])?.EndsWith($"/{Exe}\" --statusline", StringComparison.OrdinalIgnoreCase) == true;

    // ---------- the settings as a file ----------

    public static bool On => Read(SettingsPath) is { } text && Connected(text, Environment.ProcessPath!);

    /// <returns>What went wrong, or null.</returns>
    public static string? Turn(bool on)
    {
        if (!Directory.Exists(Folder)) return on ? "Claude Code isn't installed" : null;
        string path = SettingsPath;
        try
        {
            bool there = File.Exists(path);
            if (there) path = File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;
            string old = there ? File.ReadAllText(path) : "{}", now;
            if (on)
            {
                now = Connect(old, Environment.ProcessPath!, out string? before);
                if (before != null) Settings.Write(BeforePath, before);
                else if (Parse(old)["statusLine"] == null) File.Delete(BeforePath); // left from an earlier time
            }
            else now = Disconnect(old, Read(BeforePath));
            if (!JsonNode.DeepEquals(JsonNode.Parse(old), JsonNode.Parse(now)))
            {
                if (on && there) File.Copy(path, path + ".before-smart-sidebar", overwrite: true);
                Settings.Write(path, now);
            }
            if (!on) File.Delete(BeforePath);
            return null;
        }
        catch (Exception e) when (e is FormatException or JsonException) { return "Can't read Claude Code's settings"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "Can't change Claude Code's settings"; }
    }

    static string? Read(string path)
    {
        try
        {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete); // so Claude Code can still replace it meanwhile
            return new StreamReader(file).ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // Claude Code runs the status line in Git Bash when there is one, otherwise in PowerShell.
    static string? Bash => new[] { Environment.GetEnvironmentVariable("CLAUDE_CODE_GIT_BASH_PATH"), Installed("HKEY_CURRENT_USER"), Installed("HKEY_LOCAL_MACHINE") }.FirstOrDefault(File.Exists);
    static string? Installed(string root) => Registry.GetValue(root + @"\SOFTWARE\GitForWindows", "InstallPath", null) is string at ? Path.Combine(at, "bin", "bash.exe") : null;

    // ---------- asking it ----------

    /// <summary>Saves the usage limits where the status line does.</summary>
    /// <returns>What went wrong, or null.</returns>
    public static async Task<string?> SaveUsage(CancellationToken quit)
    {
        if (ClaudeUsage.Find(Home, Environment.GetEnvironmentVariable("PATH")) is not { } exe) return ClaudeUsage.NotFound;
        string? answer = await ClaudeUsage.Ask(exe, Settings.Data, TimeSpan.FromSeconds(15), quit);
        if (ClaudeUsage.Read(answer, out var limits) is { } problem) return problem;
        var own = Own();
        if (own.Count == 0) return ClaudeUsage.NoAnswer; // somebody has it open right now, so there's no telling how old the answer is
        LimitsFile.Save(limits!, Account(own), Number((own["cachedUsageUtilization"] as JsonObject)?["fetchedAtMs"]) / 1000); // when it got them. Older versions don't say, and always ask.
        return null;
    }

    // ---------- started by Claude Code ----------

    public static void Hook() => HookPipe.Send(HookPipe.Name, Input(), Environment.GetEnvironmentVariable("CLAUDE_PROJECT_DIR"),
        Terminal(Folder, Environment.GetEnvironmentVariable("CLAUDE_JOB_DIR"), Native.Runs)?.ToString() ?? Environment.GetEnvironmentVariable("CLAUDE_PID"),
        Editor(Folder, Environment.GetEnvironmentVariable("CLAUDE_CODE_SSE_PORT")));

    /// <summary>A background session (/background) runs under Claude Code's own service, so none of its parents has a window. The Claude Code it was sent from keeps showing it, and remembers that.</summary>
    /// <param name="job">The background session's own folder, called like its id. Null if it isn't one.</param>
    /// <returns>The process id of the one that shows it. Null if there is none.</returns>
    public static int? Terminal(string folder, string? job, Func<int, bool> runs)
    {
        string sessions = Path.Combine(folder, "sessions");
        if (string.IsNullOrEmpty(job) || !Directory.Exists(sessions)) return null;
        string id = Path.GetFileName(Path.TrimEndingDirectorySeparator(job));
        return (from file in Directory.EnumerateFiles(sessions, "*.json")
                let session = LimitsFile.Parse(Read(file))
                where Text(session["parkedJobId"]) == id
                let process = (int?)Number(session["pid"])
                where process is { } p && runs(p)
                orderby Number(session["updatedAt"]) descending
                select process).FirstOrDefault();
    }

    /// <summary>All windows of an editor are one program. Its extension tells every terminal a port, and leaves a file for it with what that window has open.</summary>
    /// <returns>That folder. Null outside an editor, or with more than one, because then its title has another name.</returns>
    public static string? Editor(string folder, string? port) =>
        int.TryParse(port, out int number) && LimitsFile.Parse(Read(Path.Combine(folder, "ide", number + ".lock")))["workspaceFolders"] is JsonArray { Count: 1 } open ? Text(open[0]) : null;

    /// <summary>Runs the status line from before with the same input, it writes straight to this one's output. Meanwhile saves the limits.</summary>
    public static int StatusLine()
    {
        string input = Input();
        using var line = Before(input);
        LimitsFile.Save(input, Account(Own()));
        line?.WaitForExit();
        return line?.ExitCode ?? 0;
    }

    static Process? Before(string input)
    {
        if (Text(LimitsFile.Parse(Read(BeforePath))["command"]) is not { } command) return null;
        var (shell, args) = Bash is { } bash ? (bash, new[] { "-c", command }) : ("powershell.exe", ["-NoProfile", "-Command", command]);
        var line = Process.Start(new ProcessStartInfo(shell, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, StandardInputEncoding = new System.Text.UTF8Encoding(false) })!;
        try { line.StandardInput.Write(input); line.StandardInput.Close(); }
        catch (IOException) { } // it doesn't want to know
        return line;
    }

    static string Input()
    {
        using var input = new StreamReader(Console.OpenStandardInput());
        return input.ReadToEnd();
    }

    // What Claude Code remembers for itself.
    static JsonObject Own() => LimitsFile.Parse(Read(Path.Combine(Moved ?? Home, ".claude.json")));
    static string? Account(JsonObject own) => Text((own["oauthAccount"] as JsonObject)?["accountUuid"]);
}
