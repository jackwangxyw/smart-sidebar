namespace SmartSidebar.Tests;

public sealed class LimitsTests
{
    static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1_797_733_000);
    static long In(double minutes) => Now.AddMinutes(minutes).ToUnixTimeSeconds();
    static string Claude(double five, double fiveResets, double week, double weekResets, double at = 0) =>
        FormattableString.Invariant($$"""{"five_hour": {"used_percentage": {{five}}, "resets_at": {{In(fiveResets)}} }, "at": {{In(at)}}.64, "seven_day": {"used_percentage": {{week}}, "resets_at": {{In(weekResets)}} } }""");
    static string Codex(double five, double fiveResets, double week, double weekResets, string time = "2026-12-20T02:16:40.001Z") =>
        FormattableString.Invariant($$$"""{"timestamp":"{{{time}}}","type":"event_msg","payload":{"type":"token_count","info":null,"rate_limits":{"limit_id":"codex","limit_name":null,"primary":{"used_percent":{{{five}}},"window_minutes":300,"resets_at":{{{In(fiveResets)}}} },"secondary":{"used_percent":{{{week}}},"window_minutes":10080,"resets_at":{{{In(weekResets)}}} },"credits":null,"plan_type":"plus"} } }""");

    [Fact]
    public void Claude_file()
    {
        var l = Limits.FromClaude(Claude(51, 134, 23.5, 5000))!;
        Assert.Equal(new Usage(51, 23.5, "2h 14m left"), l.Show(Now));
    }

    [Fact]
    public void What_the_status_line_really_wrote() => Assert.Equal(new Usage(51, 23, "2h 53m left"),
        Limits.FromClaude("""{"five_hour": {"used_percentage": 51, "resets_at": 1797743400}, "at": 1797733380.6409667, "seven_day": {"used_percentage": 23, "resets_at": 1798228800}}""")!.Show(Now));

    [Theory]
    [InlineData(""), InlineData("{"), InlineData("null"), InlineData("[]"), InlineData("7"), InlineData("{}"), InlineData("\0\0\0")]
    [InlineData("""{"five_hour": {"used_percentage": 51, "res""")]
    [InlineData("""{"five_hour": 5, "at": 1797733380}""")]
    [InlineData("""{"five_hour": {"used_percentage": "many", "resets_at": 1797743400}, "at": 1797733380}""")]
    [InlineData("""{"five_hour": {"used_percentage": 51, "resets_at": 1e300}, "at": 1797733380}""")]
    [InlineData("""{"five_hour": {"used_percentage": 51, "resets_at": 1797743400}}""")] // no idea how old
    public void Broken_files_say_nothing(string text) => Assert.Null(Limits.FromClaude(text));

    [Fact]
    public void One_window_can_be_missing()
    {
        Assert.Equal(new Usage(51, null, "2h 53m left"), Limits.FromClaude("""{"five_hour": {"used_percentage": 51, "resets_at": 1797743400}, "at": 1797733000}""")!.Show(Now));
        Assert.Equal(new Usage(null, 23, ""), Limits.FromClaude("""{"seven_day": {"used_percentage": 23, "resets_at": 1798228800}, "at": 1797733000}""")!.Show(Now));
    }

    [Fact]
    public void No_window_running_is_known_too() => Assert.Equal(new Usage(null, null, ""), Limits.FromClaude("""{"account": "me", "at": 1797733000}""")!.Show(Now));

    [Theory]
    [InlineData(299, "4h 59m left"), InlineData(60, "1h 0m left"), InlineData(59.5, "59m left"), InlineData(0.5, "1m left")]
    public void Time_left(double minutes, string note) => Assert.Equal(note, Limits.FromClaude(Claude(1, minutes, 1, 9000))!.Show(Now).Note);

    [Theory]
    [InlineData(14, "1h 40m left"), InlineData(16.1, "16m old"), InlineData(90, "1h old"), InlineData(150, "2h old")]
    public void Old_numbers_say_how_old(double age, string note) => Assert.Equal(note, Limits.FromClaude(Claude(50, 100, 10, 9000, -age))!.Show(Now).Note);

    [Fact]
    public void After_a_reset_the_old_percentage_is_gone()
    {
        Assert.Equal(new Usage(null, 23, "3h old"), Limits.FromClaude(Claude(96, -1, 23, 5000, -190))!.Show(Now));
        Assert.Equal(new Usage(null, null, "9d old"), Limits.FromClaude(Claude(96, -9000, 23, -500, -13500))!.Show(Now));
        Assert.Equal(new Usage(null, 23, ""), Limits.FromClaude(Claude(96, -1, 23, 5000, -5))!.Show(Now)); // just reset
    }

    [Fact]
    public void Codex_uses_the_newest_line_that_has_limits()
    {
        var l = Limits.FromCodex(["{\"type\":\"session_meta\"}", Codex(10, 50, 1, 900), Codex(21, 100, 12, 9000), "{\"timestamp\":\"2026-12-20T02:16:50.001Z\",\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\",\"rate_limits\":null}}", "{\"type\":\"respon"])!;
        Assert.Equal(new Usage(21, 12, "1h 40m left"), l.Show(Now));
    }

    [Fact]
    public void Codex_windows_are_told_apart_by_length_not_by_place()
    {
        string swapped = Codex(21, 100, 12, 9000).Replace("\"primary\"", "\"x\"").Replace("\"secondary\"", "\"primary\"").Replace("\"x\"", "\"secondary\"");
        Assert.Equal((21.0, 12.0), (Limits.FromCodex([swapped])!.Show(Now).Now!.Value, Limits.FromCodex([swapped])!.Show(Now).Week!.Value));
    }

    [Fact]
    public void Codex_without_numbers()
    {
        Assert.Null(Limits.FromCodex([]));
        Assert.Null(Limits.FromCodex(["", "nope", "{\"payload\":{\"rate_limits\":{}}}", "{\"rate_limits\":3}"]));
        var old = Limits.FromCodex([Codex(43, -250000, 27, -240000, "2026-06-27T01:06:46.001Z")])!.Show(Now);
        Assert.Equal((null, null, "176d old"), (old.Now, old.Week, old.Note));
    }

    [Theory] // warns once on the way up, never for what it finds when it starts
    [InlineData(null, 95, Alert.None), InlineData(80.0, 89, Alert.None), InlineData(89.0, 90, Alert.High), InlineData(91.0, 95, Alert.None)]
    [InlineData(95.0, 100, Alert.Out), InlineData(50.0, 100, Alert.Out), InlineData(100.0, 100, Alert.None), InlineData(95.0, 3, Alert.None)]
    public void Warnings(double? before, double now, Alert alert) =>
        Assert.Equal(alert, Limits.Warning(before is { } b ? Limits.FromClaude(Claude(b, 100, 1, 9000, -1)) : null, Limits.FromClaude(Claude(now, 100, 1, 9000))!, Now));

    [Theory]
    [InlineData(79.9, 100, 300), InlineData(80, 100, 75), InlineData(99.9, 100, 75), InlineData(100, 100, 300), InlineData(95, -1, 300)] // used up, or over already: nothing to warn about soon
    public void Asks_more_often_close_to_the_limit(double percent, double minutes, double seconds) =>
        Assert.Equal(TimeSpan.FromSeconds(seconds), Limits.AskAgain(Limits.FromClaude(Claude(percent, minutes, 1, 9000)), Now));

    [Fact]
    public void Asks_now_and_then_when_nothing_is_known() => Assert.Equal(TimeSpan.FromSeconds(300), Limits.AskAgain(null, Now));

    [Fact]
    public void Warnings_after_a_reset_start_from_zero()
    {
        var old = Limits.FromClaude(Claude(97, -1, 1, 9000, -10));
        Assert.Equal(Alert.None, Limits.Warning(old, Limits.FromClaude(Claude(4, 299, 1, 9000))!, Now));
        Assert.Equal(Alert.High, Limits.Warning(old, Limits.FromClaude(Claude(92, 200, 1, 9000))!, Now));
        Assert.Equal(Alert.None, Limits.Warning(Limits.FromClaude(Claude(50, 10, 1, 9000)), old!, Now)); // the new one is over already
        var none = Limits.FromClaude("""{"seven_day": {"used_percentage": 23, "resets_at": 1798228800}, "at": 1797733000}"""); // no 5-hour window was running
        Assert.Equal(Alert.High, Limits.Warning(none, Limits.FromClaude(Claude(92, 200, 1, 9000))!, Now));
        Assert.Equal(Alert.Out, Limits.Warning(none, Limits.FromClaude(Claude(100, 200, 1, 9000))!, Now));
        Assert.Equal(Alert.None, Limits.Warning(none, Limits.FromClaude(Claude(4, 299, 1, 9000))!, Now));
    }
}

public sealed class ClaudeTests
{
    [Fact]
    public void Hook_messages()
    {
        Assert.Equal(new ClaudeEvent(true, @"C:\code\Smart Sidebar", 19672), ClaudeEvent.Parse("""{"event":"Stop","cwd":"C:\\code\\Smart Sidebar","pid":19672,"session":"x"}"""));
        Assert.Equal(new ClaudeEvent(false, @"C:\code\Isotone", 0), ClaudeEvent.Parse("""{"event":"Notification","cwd":"C:\\code\\Isotone"}"""));
        var moved = ClaudeEvent.Parse("""{"event":"Stop","cwd":"C:\\code\\ui","pid":27,"editor":"c:\\code\\firmware"}""")!;
        Assert.Equal((@"c:\code\firmware", "Finished in ui"), (moved.Editor, moved.Text)); // it runs in another folder's window
        Assert.Equal("Finished in Smart Sidebar", new ClaudeEvent(true, @"C:\code\Smart Sidebar\", 0).Text);
        Assert.Equal("Needs you in Isotone", new ClaudeEvent(false, @"C:/code/Isotone", 0).Text);
        Assert.Equal("Finished", new ClaudeEvent(true, "", 0).Text);
        Assert.Equal(@"Finished in C:\", new ClaudeEvent(true, @"C:\", 0).Text);
    }

    [Theory]
    [InlineData(""), InlineData("{"), InlineData("[]"), InlineData("null"), InlineData("{}"), InlineData("""{"event":"SessionStart","cwd":"C:\\"}"""), InlineData("""{"event":5}"""), InlineData("""{"event":"Stop","pid":"abc"}"""), InlineData("""{"event":"Stop","pid":99999999999}""")]
    public void Anything_else_is_ignored(string text) => Assert.Null(ClaudeEvent.Parse(text));

    static nint Pick(string cwd, params string[] titles) => ClaudeWindow.Pick([.. titles.Select((t, i) => ((nint)(i + 1), t))], cwd);

    [Fact]
    public void Picks_the_window_with_the_sessions_folder()
    {
        Assert.Equal(0, Pick(@"C:\code\a"));
        Assert.Equal(1, Pick(@"C:\code\a", "anything"));
        string[] code = ["Motion.cs - Isotone - Visual Studio Code", "\u25cf PLAN.md - Smart Sidebar - Visual Studio Code", "Visual Studio Code"];
        Assert.Equal(2, Pick(@"C:\code\Smart Sidebar", code));
        Assert.Equal(2, Pick(@"C:\code\Smart Sidebar\src\SmartSidebar", code)); // a folder inside it
        Assert.Equal(1, Pick(@"C:\code\Isotone", code));
        Assert.Equal(1, Pick(@"C:\code\Smart", code)); // only part of a name: no match, so the frontmost
        Assert.Equal(2, Pick(@"C:\code\B", "x - A - Visual Studio Code", "b - Visual Studio Code")); // Windows doesn't care about case
        Assert.Equal(1, Pick("", "one", "two"));
        string[] more = ["x - A - Visual Studio Code", "Motion.cs - Isotone (Workspace) - Visual Studio Code", "main.py - robot [SSH: pit] - Visual Studio Code", "robot [WSL: Ubuntu] - Visual Studio Code"];
        Assert.Equal(2, Pick(@"C:\code\Isotone", more));
        Assert.Equal(3, Pick("/home/me/robot", more));
        Assert.Equal(1, Pick(@"C:\code\SSH", more));
        Assert.Equal(2, Pick(@"C:\code\Robot [2026]", "x - A - Visual Studio Code", "Robot [2026] - Visual Studio Code")); // it's really called that
    }

    [Theory]
    [InlineData("Claude - Google Chrome", true), InlineData("Fixing a hinge - Claude - Google Chrome", true), InlineData("New chat - Claude \u2014 Mozilla Firefox", true), InlineData("Claude", true)]
    [InlineData("Claude - Personal - Microsoft\u200b Edge", true), InlineData("Fixing a hinge - Claude and 3 more pages - Profile 1 - Microsoft\u200b Edge", true), InlineData("Claude and 1 more page - Personal - Microsoft Edge", true), InlineData("Claude - [InPrivate] - Microsoft\u200b Edge", true), InlineData("Claude - Microsoft\u200b Edge", true), InlineData("Fixing a hinge - Claude - Microsoft\u200b Edge", true), InlineData("Claude and 2 more pages - Microsoft\u200b Edge", true)]
    [InlineData("Claude - Google Docs - Google Chrome", false), InlineData("Claude and 3 more pages of notes - Personal - Microsoft\u200b Edge", false), InlineData("Claude - Google Docs - Personal - Microsoft\u200b Edge", false)]
    [InlineData("Claude Monet - Wikipedia - Google Chrome", false), InlineData("Who is Claude? - Google Search - Google Chrome", false), InlineData("", false)]
    public void Claude_in_a_browser_tab(string title, bool claude) => Assert.Equal(claude, ClaudeWindow.IsClaudeTab(title));
}
