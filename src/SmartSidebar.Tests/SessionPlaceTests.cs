using System.IO;

namespace SmartSidebar.Tests;

public sealed class SessionPlaceTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("smart-sidebar-test-").FullName;
    readonly HashSet<int> processes = [20, 21, 27];
    public void Dispose() => Directory.Delete(folder, recursive: true);

    void Write(string name, string text)
    {
        string path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }
    int? Terminal(string? job) => ClaudeCode.Terminal(folder, job, processes.Contains);
    string? Editor(string? port) => ClaudeCode.Editor(folder, port);

    [Fact]
    public void A_background_session_is_in_the_terminal_that_shows_it()
    {
        Assert.Null(Terminal(@"C:\x\jobs\dba489ca")); // no sessions folder at all
        Write("sessions/27.json", """{"pid":27,"kind":"interactive"}""");
        Write("sessions/46.json", """{"pid":46,"kind":"bg","jobId":"dba489ca"}""");
        Write("sessions/20.json", """{"pid":20,"kind":"interactive","parkedJobId":"dba489ca","updatedAt":5}""");
        Write("sessions/20.abc.key", "secret");
        Assert.Equal(20, Terminal(@"C:\x\jobs\dba489ca"));
        Assert.Equal(20, Terminal("C:/x/jobs/dba489ca/"));
        Assert.Null(Terminal(@"C:\x\jobs\dba4"));
        Assert.Null(Terminal(null)); // not a background session
        Assert.Null(Terminal(""));
    }

    [Fact]
    public void The_terminal_used_last_counts_and_closed_ones_dont()
    {
        Write("sessions/20.json", """{"pid":20,"parkedJobId":"a","updatedAt":5}""");
        Write("sessions/21.json", """{"pid":21,"parkedJobId":"a","updatedAt":1798326665923}""");
        Write("sessions/99.json", """{"pid":99,"parkedJobId":"a","updatedAt":1798326665999}""");
        Assert.Equal(21, Terminal(@"C:\jobs\a"));
        processes.Remove(21); Assert.Equal(20, Terminal(@"C:\jobs\a"));
        processes.Clear(); Assert.Null(Terminal(@"C:\jobs\a"));
    }

    [Fact]
    public void Damaged_records_are_left_out()
    {
        Write("sessions/1.json", ""); Write("sessions/2.json", "{"); Write("sessions/3.json", "[]");
        Write("sessions/4.json", """{"parkedJobId":"a"}"""); Write("sessions/5.json", """{"pid":"x","parkedJobId":"a"}"""); Write("sessions/6.json", """{"pid":20,"parkedJobId":7}""");
        Assert.Null(Terminal(@"C:\jobs\a"));
        Write("sessions/7.json", """{"pid":20,"parkedJobId":"a"}"""); // no time
        Assert.Equal(20, Terminal(@"C:\jobs\a"));
    }

    [Fact]
    public void An_editors_terminal_is_in_the_window_with_the_editors_folder()
    {
        Assert.Null(Editor("20506")); // no such file
        Write("ide/20506.lock", """{"pid":24,"workspaceFolders":["c:\\code\\x6100-firmware"],"ideName":"Visual Studio Code"}""");
        Assert.Equal(@"c:\code\x6100-firmware", Editor("20506"));
        Assert.Null(Editor(null)); // not in an editor
        Assert.Null(Editor(""));
        Assert.Null(Editor(@"..\ide\20506"));
    }

    [Theory, InlineData(""), InlineData("{"), InlineData("{}"), InlineData("""{"workspaceFolders":[]}"""), InlineData("""{"workspaceFolders":"a"}"""), InlineData("""{"workspaceFolders":[5]}""")]
    [InlineData("""{"workspaceFolders":["C:\\a","C:\\b"]}""")] // the window has the workspace's own name then
    public void An_editor_that_doesnt_say_one_folder(string text)
    {
        Write("ide/1.lock", text);
        Assert.Null(Editor("1"));
    }
}
