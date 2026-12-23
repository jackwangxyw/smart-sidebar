using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;

namespace SmartSidebar.Tests;

public sealed class ClaudeUsageTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("SmartSidebarTest").FullName;
    public void Dispose() => Directory.Delete(folder, recursive: true);

    // ---------- the answer ----------

    static string Answer(string limits, string available = "true") =>
        """{"type":"control_response","response":{"subtype":"success","request_id":"usage","response":{"session":{},"subscription_type":"pro","rate_limits_available":""" + available + ""","rate_limits":""" + limits + "}}}";

    static (double Used, double Resets)? Window(JsonObject? limits, string name) => limits?[name] is { } w ? ((double)w["used_percentage"]!, (double)w["resets_at"]!) : null;

    // Real, from Claude Code 2.1.357 on 2026-12-22. The whole numbers are rounded up.
    [Fact]
    public void Reads_a_real_answer()
    {
        Assert.Null(ClaudeUsage.Read(Answer("""{"five_hour":{"utilization":56,"resets_at":"2026-12-23T07:50:00+00:00","utilization_precise":55.8,"limit_dollars":null},"seven_day":{"utilization":8,"resets_at":"2026-12-25T20:00:00+00:00","utilization_precise":7.4},"seven_day_opus":null,"limits":[]}"""), out var limits));
        Assert.Equal((55.8, 1798012200), Window(limits, "five_hour"));
        Assert.Equal((7.4, 1798228800), Window(limits, "seven_day"));
    }

    [Theory, InlineData(56, 55), InlineData(100, 99), InlineData(0, 0)]
    public void A_whole_number_was_rounded_up_so_its_less(double whole, double used)
    {
        Assert.Null(ClaudeUsage.Read(Answer("{\"five_hour\":{\"utilization\":" + whole + ""","resets_at":"2026-12-23T07:50:00Z"},"seven_day":{"utilization":8,"resets_at":"2026-12-25T20:00:00Z"}}"""), out var limits));
        Assert.Equal((used, 1798012200), Window(limits, "five_hour"));
    }

    [Theory, InlineData("2026-12-23T07:49:59.943648+00:00"), InlineData("2026-12-23T07:50:00.2+00:00"), InlineData("2026-12-22T23:50:00-08:00")]
    public void The_end_is_the_same_whole_second_the_status_line_has(string resets)
    {
        Assert.Null(ClaudeUsage.Read(Answer("{\"five_hour\":{\"utilization\":1,\"resets_at\":\"" + resets + "\"},\"seven_day\":null}"), out var limits));
        Assert.Equal((0, 1798012200), Window(limits, "five_hour"));
    }

    [Theory, InlineData("null"), InlineData("""{"utilization":0,"resets_at":null}""")]
    public void A_window_that_hasnt_started_is_left_out(string five)
    {
        Assert.Null(ClaudeUsage.Read(Answer("""{"five_hour":""" + five + ""","seven_day":{"utilization":8,"resets_at":"2026-12-25T20:00:00Z"}}"""), out var limits));
        Assert.Null(Window(limits, "five_hour"));
        Assert.Equal((7, 1798228800), Window(limits, "seven_day"));
    }

    [Fact]
    public void Says_when_it_isnt_signed_in() => Assert.Equal(ClaudeUsage.SignedOut, ClaudeUsage.Read(Answer("null", available: "false"), out _));

    [Theory, InlineData("null"), InlineData("[]"), InlineData("{}"), InlineData("""{"five_hour":null}"""), InlineData("""{"five_hour":3,"seven_day":null}"""),
        InlineData("""{"five_hour":{"utilization":"5","resets_at":"2026-12-25T20:00:00Z"},"seven_day":null}"""), InlineData("""{"five_hour":{"resets_at":"2026-12-25T20:00:00Z"},"seven_day":null}"""),
        InlineData("""{"five_hour":{"utilization":5,"resets_at":"soon"},"seven_day":null}"""), InlineData("""{"five_hour":{"utilization":5,"resets_at":7},"seven_day":null}""")]
    public void Anything_else_is_no_answer(string limits)
    {
        Assert.Equal(ClaudeUsage.NoAnswer, ClaudeUsage.Read(Answer(limits), out var none));
        Assert.Null(none);
    }

    [Theory, InlineData(null), InlineData(""), InlineData("what"), InlineData("[]"), InlineData("""{"type":"control_response"}"""),
        InlineData("""{"type":"control_response","response":{"subtype":"error","request_id":"usage","error":"Unsupported control request subtype: get_usage"}}""")]
    public void An_error_or_garbage_is_no_answer(string? answer) => Assert.Equal(ClaudeUsage.NoAnswer, ClaudeUsage.Read(answer, out _));

    // ---------- finding it ----------

    string Put(string path)
    {
        path = Path.Combine(folder, path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
        return path;
    }

    [Fact]
    public void Finds_it_where_its_installer_puts_it_even_when_thats_not_on_the_path()
    {
        string exe = Put(@".local\bin\claude.exe");
        Assert.Equal(exe, ClaudeUsage.Find(folder, null));
    }

    [Fact]
    public void Finds_it_on_the_path()
    {
        string npm = Put(@"npm\claude.cmd");
        Put(@"npm\claude"); // npm's one for Git Bash
        string path = $@"{folder}\gone;;relative;""{folder}\npm"";{folder}\later";
        Assert.Equal(npm, ClaudeUsage.Find(folder, path));
        Put(@"later\claude.exe");
        Assert.Equal(npm, ClaudeUsage.Find(folder, path)); // the first folder wins
        string exe = Put(@"npm\claude.exe");
        Assert.Equal(exe, ClaudeUsage.Find(folder, path));
    }

    [Fact]
    public void Finds_nothing_when_it_isnt_there() => Assert.Null(ClaudeUsage.Find(folder, folder));

    // ---------- asking ----------

    string Fake(string script)
    {
        string path = Path.Combine(folder, "claude.cmd");
        File.WriteAllText(path, "@echo off\r\n" + script);
        return path;
    }

    [Fact]
    public async Task Asks_and_takes_the_answer_out_of_the_other_lines()
    {
        string exe = Fake("set /p ask=\r\necho %ask%>asked.txt\r\necho {\"type\":\"system\"}\r\necho what\r\necho {\"type\":\"control_response\",\"response\":{\"request_id\":\"other\"}}\r\necho {\"type\":\"control_response\",\"response\":{\"request_id\":\"usage\"}}\r\necho {\"type\":\"result\"}\r\n");
        Assert.Equal("""{"type":"control_response","response":{"request_id":"usage"}}""", await ClaudeUsage.Ask(exe, folder, TimeSpan.FromSeconds(10), default));
        var asked = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "asked.txt")))!; // also fails on a byte order mark
        Assert.Equal("get_usage", (string?)asked["request"]!["subtype"]);
    }

    // With one of these Claude Code uses it instead of the plan it's signed in to, and has no limits.
    [Theory, InlineData("ANTHROPIC_API_KEY"), InlineData("ANTHROPIC_AUTH_TOKEN")]
    public async Task Doesnt_pass_on_an_api_key(string name)
    {
        Environment.SetEnvironmentVariable(name, "secret");
        try { await ClaudeUsage.Ask(Fake($"echo [%{name}%]>key.txt\r\n"), folder, TimeSpan.FromSeconds(10), default); }
        finally { Environment.SetEnvironmentVariable(name, null); }
        Assert.Equal("[]", File.ReadAllText(Path.Combine(folder, "key.txt")).Trim());
    }

    [Fact]
    public async Task No_answer_when_it_stops_without_one() => Assert.Null(await ClaudeUsage.Ask(Fake("exit /b 1\r\n"), folder, TimeSpan.FromSeconds(10), default));

    [Fact]
    public async Task No_answer_when_it_cant_be_started() => Assert.Null(await ClaudeUsage.Ask(Path.Combine(folder, "gone.exe"), folder, TimeSpan.FromSeconds(10), default));

    [Fact]
    public async Task One_that_hangs_is_stopped_with_everything_it_started()
    {
        string exe = Fake("ping -n 60 127.0.0.1 >nul\r\n");
        var time = Stopwatch.StartNew();
        Assert.Null(await ClaudeUsage.Ask(exe, folder, TimeSpan.FromSeconds(1), default));
        Assert.InRange(time.Elapsed.TotalSeconds, 0.9, 8);
        // the folder can only be deleted (in Dispose) when nothing runs in it anymore
    }

    [Fact]
    public async Task Quitting_stops_it_right_away()
    {
        using var quit = new CancellationTokenSource(500);
        var time = Stopwatch.StartNew();
        Assert.Null(await ClaudeUsage.Ask(Fake("ping -n 60 127.0.0.1 >nul\r\n"), folder, TimeSpan.FromSeconds(30), quit.Token));
        Assert.InRange(time.Elapsed.TotalSeconds, 0.4, 8);
    }
}
