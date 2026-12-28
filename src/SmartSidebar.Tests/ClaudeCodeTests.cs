using System.IO.Pipes;
using System.Text.Json.Nodes;

namespace SmartSidebar.Tests;

public sealed class ClaudeCodeTests
{
    const string Exe = @"C:\Users\a b\Programs\Smart Sidebar\SmartSidebar.exe", Slashes = "C:/Users/a b/Programs/Smart Sidebar/SmartSidebar.exe";
    const string Line = """C:/\"Users/a b/Programs/Smart Sidebar/SmartSidebar.exe\" """; // starts in Git Bash and in PowerShell
    const string Mine = """
        {
          "model": "opus",
          "permissions": { "deny": ["Read(.env)"], "allow": ["Bash(a && b > 'ü')"] },
          "statusLine": { "type": "command", "command": "python C:/x/line.py", "padding": 1 },
          "hooks": {
            "PreToolUse": [{ "matcher": "Bash", "hooks": [{ "type": "command", "command": "guard.exe", "args": ["--hook"] }] }],
            "Stop": [{ "hooks": [{ "type": "command", "command": "beep" }] }]
          }
        }
        """;

    static void Same(string expected, string actual) => Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), JsonNode.Parse(actual)), actual);
    static string Connect(string settings, out string? before) => ClaudeCode.Connect(settings, Exe, out before);

    [Fact]
    public void Connecting_adds_hooks_and_wraps_the_status_line()
    {
        string now = Connect(Mine, out string? before);
        Same("""{ "type": "command", "command": "python C:/x/line.py", "padding": 1 }""", before!);
        var s = JsonNode.Parse(now)!;
        Same($$"""{ "type": "command", "command": "{{Line}}--statusline", "padding": 1 }""", s["statusLine"]!.ToJsonString());
        Assert.Equal(2, s["hooks"]!["Stop"]!.AsArray().Count);
        Same($$"""{ "hooks": [{ "type": "command", "command": "{{Slashes}}", "args": ["--hook"], "timeout": 15, "async": true }] }""", s["hooks"]!["Stop"]![1]!.ToJsonString());
        Assert.Equal("permission_prompt|elicitation_dialog|elicitation_url_dialog", (string?)s["hooks"]!["Notification"]![0]!["matcher"]);
        Assert.True(ClaudeCode.Connected(now, Exe));
        Assert.False(ClaudeCode.Connected(Mine, Exe));
        Assert.Contains("a && b > 'ü'", now); // not \u0026
    }

    [Theory, InlineData(Mine), InlineData("{}"), InlineData("""{ "hooks": { "Stop": [] }, "model": "x" }"""), InlineData("""{ "statusLine": { "type": "command", "command": "a" } }""")]
    public void Disconnecting_puts_everything_back(string settings)
    {
        string now = Connect(settings, out string? before), back = ClaudeCode.Disconnect(now, before);
        Assert.False(ClaudeCode.Connected(back, Exe));
        if (settings.Contains("[]")) settings = """{ "model": "x" }"""; // an empty list means the same as none
        Same(settings, back);
    }

    [Fact]
    public void Connecting_twice_changes_nothing_and_keeps_the_old_status_line()
    {
        string once = Connect(Mine, out _), twice = Connect(once, out string? before);
        Same(once, twice);
        Assert.Null(before); // nothing new to remember
    }

    [Fact]
    public void Another_copy_takes_over()
    {
        string other = ClaudeCode.Connect(Mine, @"D:\old\SmartSidebar.exe", out _);
        Assert.False(ClaudeCode.Connected(other, Exe));
        string now = Connect(other, out string? before);
        Assert.Null(before);
        Assert.DoesNotContain("D:/old", now);
        Same(Connect(Mine, out _), now);
    }

    [Fact]
    public void Leaves_a_status_line_that_was_changed_since()
    {
        var s = JsonNode.Parse(Connect(Mine, out string? before))!;
        s["statusLine"] = new JsonObject { ["type"] = "command", ["command"] = "new one" };
        Assert.False(ClaudeCode.Connected(s.ToJsonString(), Exe));
        Assert.Equal("new one", (string?)JsonNode.Parse(ClaudeCode.Disconnect(s.ToJsonString(), before))!["statusLine"]!["command"]);
    }

    [Theory, InlineData("["), InlineData("[]"), InlineData("null"), InlineData("\"x\""), InlineData("{ // note\n}"), InlineData("""{ "a": 1, "a": 2 }"""), InlineData("""{ "hooks": { "Stop": [], "Stop": [] } }"""), InlineData("""{ "statusLine": { "command": "a", "command": "b" } }"""), InlineData("""{ "hooks": { "Stop": [{ "hooks": [{ "command": "a", "command": "b" }] }] } }"""), InlineData("""{ "hooks": [] }"""), InlineData("""{ "hooks": { "Stop": {} } }""")]
    public void Doesnt_touch_settings_it_doesnt_understand(string settings)
    {
        Assert.Throws<FormatException>(() => Connect(settings, out _));
        Assert.Throws<FormatException>(() => ClaudeCode.Disconnect(settings, null));
        Assert.False(ClaudeCode.Connected(settings, Exe));
    }

    [Theory]
    [InlineData("""{"hook_event_name":"Stop","cwd":"C:\\a\\deep"}""", @"C:\a", "12", true, @"C:\a", 12)]
    [InlineData("""{"hook_event_name":"Notification","cwd":"C:\\b\u00fc"}""", null, null, false, "C:\\b\u00fc", 0)]
    public async Task The_hook_reports_to_the_sidebar(string input, string? project, string? pid, bool done, string folder, int process)
    {
        string name = "SmartSidebarTest" + Guid.NewGuid();
        using var stop = new CancellationTokenSource();
        var heard = new List<ClaudeEvent>();
        var listening = HookPipe.Listen(name, heard.Add, stop.Token);
        await Task.Run(() => HookPipe.Send(name, input, project, pid));
        for (int i = 0; i < 100 && heard.Count < 1; i++) await Task.Delay(20);
        Assert.Equal([new(done, folder, process)], heard);
        stop.Cancel();
        await listening;
    }

    [Fact]
    public async Task The_hook_also_says_what_the_editor_has_open()
    {
        string name = "SmartSidebarTest" + Guid.NewGuid();
        using var stop = new CancellationTokenSource();
        var heard = new List<ClaudeEvent>();
        var listening = HookPipe.Listen(name, heard.Add, stop.Token);
        await Task.Run(() => HookPipe.Send(name, """{"hook_event_name":"Stop"}""", @"C:\ui", "7", @"c:\firmware"));
        for (int i = 0; i < 100 && heard.Count < 1; i++) await Task.Delay(20);
        Assert.Equal([new(true, @"C:\ui", 7, @"c:\firmware")], heard);
        stop.Cancel();
        await listening;
    }

    [Theory, InlineData(""), InlineData("["), InlineData("null"), InlineData("""{"hook_event_name":"Stop"}""")]
    public void The_hook_never_fails(string input) => HookPipe.Send("SmartSidebarTest" + Guid.NewGuid(), input, null, "x"); // nobody listens
}
