using System.Diagnostics;
using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace SmartSidebar;

/// <summary>
/// Claude Code's settings start this program for its messages (--hook) and as its status line (--statusline), the only place that gets the usage limits.
/// There can be just one status line, so the one that was there before is remembered and still shown.
/// </summary>
static partial class ClaudeCode
{
    const string File = "SmartSidebar.exe";
    static string Folder => Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } moved ? moved : Path.Combine(Home, ".claude");
    static string Home => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    static string SettingsPath => Path.Combine(Folder, "settings.json");
    static string BeforePath => Path.Combine(Path.GetDirectoryName(Settings.DefaultPath)!, "statusline-before.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    // ---------- the settings as text ----------

    /// <param name="bash">Claude Code runs the status line in Git Bash when there is one, otherwise in PowerShell.</param>
    /// <param name="before">The status line it replaced. Null if there was none, or just this one.</param>
    /// <exception cref="FormatException">The settings aren't what they should be, so better not touch them.</exception>
    public static string Connect(string settings, string exe, bool bash, out string? before)
    {
        var all = Parse(settings);
        RemoveHooks(all);
        var old = all["statusLine"] as JsonObject;
        before = old == null || IsOurs(old) ? null : old.ToJsonString(Json);

        string path = exe.Replace('\\', '/');
        var line = old?.DeepClone().AsObject() ?? [];
        line["type"] = "command";
        line["command"] = Command(path, bash);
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

    /// <param name="before">What <see cref="Connect(string, string, bool, out string?)"/> replaced.</param>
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
            return Text((all["statusLine"] as JsonObject)?["command"]) is { } line && (line == Command(path, true) || line == Command(path, false))
                && Hooks(all).Count(h => IsOurs(h.Hook) && Text(h.Hook["command"]) == path) == 2;
        }
        catch (FormatException) { return false; }
    }

    // The second form starts in both shells, but takes 0.1 s longer.
    static string Command(string path, bool bash) => bash ? $"\"{path}\" --statusline" : $"powershell -NoProfile -Command \"& '{path.Replace("'", "''")}' --statusline\"";

    static JsonObject Parse(string settings)
    {
        try
        {
            var all = JsonNode.Parse(settings) as JsonObject ?? throw new FormatException();
            if (all["hooks"] is { } hooks && (hooks is not JsonObject events || events.Any(e => e.Value is not JsonArray))) throw new FormatException();
            return all;
        }
        catch (Exception e) when (e is JsonException or ArgumentException) { throw new FormatException(null, e); } // ArgumentException: the same name twice
    }

    static string? Text(JsonNode? node) => node is JsonValue v && v.TryGetValue(out string? text) ? text : null;

    static IEnumerable<(JsonArray In, JsonObject Hook)> Hooks(JsonObject all) =>
        from e in all["hooks"] as JsonObject ?? []
        from groups in new[] { e.Value!.AsArray() }
        from g in groups.OfType<JsonObject>()
        where g["hooks"] is JsonArray
        from h in g["hooks"]!.AsArray().OfType<JsonObject>()
        select (g["hooks"]!.AsArray(), h);

    static void RemoveHooks(JsonObject all)
    {
        foreach (var (list, hook) in Hooks(all).Where(h => IsOurs(h.Hook)).ToList())
        {
            list.Remove(hook);
            if (list.Count > 0) continue;
            var group = list.Parent!;
            group.Parent!.AsArray().Remove(group);
        }
        if (all["hooks"] is not JsonObject hooks) return;
        foreach (string empty in hooks.Where(e => e.Value!.AsArray().Count == 0).Select(e => e.Key).ToList()) hooks.Remove(empty);
        if (hooks.Count == 0) all.Remove("hooks");
    }

    // Any copy of this program.
    static bool IsOurs(JsonObject entry) => Text(entry["command"]) is { } command
        && (entry["args"] is JsonArray { Count: 1 } args ? Text(args[0]) == "--hook" && Path.GetFileName(command).Equals(File, StringComparison.OrdinalIgnoreCase) : OurLine().IsMatch(command));
    [GeneratedRegex(@"[/\\]SmartSidebar\.exe[""'] --statusline""?$", RegexOptions.IgnoreCase)] private static partial Regex OurLine();

    // ---------- the settings as a file ----------

    public static bool On => Read(SettingsPath) is { } text && Connected(text, Environment.ProcessPath!);

    /// <returns>What went wrong, or null.</returns>
    public static string? Turn(bool on)
    {
        if (!Directory.Exists(Folder)) return on ? "Claude Code isn't installed" : null;
        string path = SettingsPath;
        try
        {
            bool there = System.IO.File.Exists(path);
            if (there) path = System.IO.File.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName ?? path;
            string old = there ? System.IO.File.ReadAllText(path) : "{}", now;
            if (on)
            {
                now = Connect(old, Environment.ProcessPath!, Bash != null, out string? before);
                if (before != null) Write(BeforePath, before);
                else if (Parse(old)["statusLine"] == null) System.IO.File.Delete(BeforePath); // left from an earlier time
                if (there) System.IO.File.Copy(path, path + ".before-smart-sidebar", overwrite: true);
            }
            else now = Disconnect(old, Read(BeforePath));
            if (!JsonNode.DeepEquals(JsonNode.Parse(old), JsonNode.Parse(now))) Write(path, now);
            if (!on) System.IO.File.Delete(BeforePath);
            return null;
        }
        catch (Exception e) when (e is FormatException or JsonException) { return "Can't read Claude Code's settings"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "Can't change Claude Code's settings"; }
    }

    static string? Read(string path)
    {
        try { return System.IO.File.ReadAllText(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // Swapped in, so a crash halfway can't damage it.
    static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        System.IO.File.WriteAllText(path + ".new", text);
        System.IO.File.Move(path + ".new", path, overwrite: true);
    }

    static string? Bash
    {
        get
        {
            static string? Installed(RegistryKey root)
            {
                using var git = root.OpenSubKey(@"SOFTWARE\GitForWindows");
                return git?.GetValue("InstallPath") is string at ? Path.Combine(at, "bin", "bash.exe") : null;
            }
            string?[] places = [Environment.GetEnvironmentVariable("CLAUDE_CODE_GIT_BASH_PATH"), Installed(Registry.CurrentUser), Installed(Registry.LocalMachine)];
            return places.FirstOrDefault(System.IO.File.Exists);
        }
    }

    // ---------- started by Claude Code ----------

    public static void Hook() => HookPipe.Send(HookPipe.Name, Input(), Environment.GetEnvironmentVariable("CLAUDE_PROJECT_DIR"), Environment.GetEnvironmentVariable("CLAUDE_PID"));

    /// <summary>Saves the limits, then runs the status line from before with the same input. It writes straight to this one's output.</summary>
    public static int StatusLine()
    {
        string input = Input();
        LimitsFile.Save(input, Account());
        if (Read(BeforePath) is not { } before || Text((JsonNode.Parse(before) as JsonObject)?["command"]) is not { } command) return 0;
        var start = new ProcessStartInfo { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, StandardInputEncoding = new System.Text.UTF8Encoding(false) };
        string? bash = Bash;
        start.FileName = bash ?? "powershell.exe";
        foreach (string a in bash != null ? ["-c", command] : new[] { "-NoProfile", "-Command", command }) start.ArgumentList.Add(a);
        using var line = Process.Start(start)!;
        try { line.StandardInput.Write(input); line.StandardInput.Close(); }
        catch (IOException) { } // it doesn't want to know
        line.WaitForExit();
        return line.ExitCode;
    }

    static string Input()
    {
        using var input = new StreamReader(Console.OpenStandardInput());
        return input.ReadToEnd();
    }

    static string? Account()
    {
        string path = Path.Combine(Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR") is { Length: > 0 } moved ? moved : Home, ".claude.json");
        try { return Text(((JsonNode.Parse(Read(path) ?? "null") as JsonObject)?["oauthAccount"] as JsonObject)?["accountUuid"]); }
        catch (JsonException) { return null; } // being written
    }
}
