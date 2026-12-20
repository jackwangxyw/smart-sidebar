using System.IO;

namespace SmartSidebar.Tests;

public sealed class RecentTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("smart-sidebar-test-").FullName;
    readonly DateTime start = DateTime.Now.AddHours(-5);
    public void Dispose() => Directory.Delete(folder, true);

    string Make(string name, int minute, string text = "x", int? changed = null)
    {
        string path = Path.Combine(folder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        File.SetCreationTime(path, start.AddMinutes(minute));
        File.SetLastWriteTime(path, start.AddMinutes(changed ?? minute));
        return path;
    }
    string[] Names(int count = 4, params string[] folders) => [.. Recent.Newest(folders.Length > 0 ? folders : [folder], count).Select(Path.GetFileName)!];

    [Fact]
    public void Newest_first_and_no_more_than_asked()
    {
        Make("b.txt", 2); Make("d.txt", 4); Make("a.txt", 1); Make("c.txt", 3); Make("e.txt", 5);
        Assert.Equal(["e.txt", "d.txt", "c.txt", "b.txt"], Names());
        Assert.Equal(["e.txt"], Names(1));
    }

    [Fact]
    public void A_file_moved_in_or_changed_lately_counts_as_new()
    {
        Make("old file, just moved here.step", 30, changed: -90000);
        Make("made early, changed late.txt", 1, changed: 40);
        Make("between.txt", 20);
        Assert.Equal(["made early, changed late.txt", "old file, just moved here.step", "between.txt"], Names());
    }

    [Theory]
    [InlineData("movie.mp4.crdownload"), InlineData("movie.mp4.part"), InlineData("x.partial"), InlineData("x.download"), InlineData("x.opdownload"), InlineData("x.tmp"), InlineData("X.TMP"), InlineData("~$report.docx"), InlineData("Unconfirmed 1234.crdownload")]
    public void Unfinished_and_junk_files_stay_out(string name) { Make(name, 9); Make("real.txt", 1); Assert.Equal(["real.txt"], Names()); }

    [Fact]
    public void Empty_hidden_and_system_files_stay_out()
    {
        Make("placeholder.mp4", 9, ""); // Firefox makes this one while the .part file grows
        File.SetAttributes(Make("hidden.txt", 8), FileAttributes.Hidden);
        File.SetAttributes(Make("system.txt", 7), FileAttributes.System);
        Make("real.txt", 1);
        Assert.Equal(["real.txt"], Names());
    }

    [Fact]
    public void A_file_still_being_written_stays_out_until_it_is_done()
    {
        Make("real.txt", 1);
        string busy = Path.Combine(folder, "busy.zip");
        using (var writer = new FileStream(busy, FileMode.Create, FileAccess.Write, FileShare.Read)) { writer.Write([1, 2, 3]); writer.Flush(); Assert.Equal(["real.txt"], Names()); }
        Assert.Equal(["busy.zip", "real.txt"], Names());
    }

    [Fact]
    public void A_file_open_in_a_reader_is_fine()
    {
        string path = Make("open.pdf", 1);
        using var reader = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.Equal(["open.pdf"], Names());
    }

    [Fact]
    public void Several_folders_mix_and_missing_ones_are_skipped()
    {
        Make(@"one\a.txt", 1); Make(@"two\b.txt", 2); Make(@"one\c.txt", 3); Make(@"one\deeper\d.txt", 4);
        Assert.Equal(["c.txt", "b.txt", "a.txt"], Names(4, Path.Combine(folder, "one"), Path.Combine(folder, "gone"), Path.Combine(folder, "two"), Path.Combine(folder, "one")));
        Assert.Empty(Names(4, Path.Combine(folder, "gone")));
    }
}

public sealed class FilesTests
{
    [Theory]
    [InlineData(@"C:\x\a.step", "STEP"), InlineData("b.PDF", "PDF"), InlineData("noext", "FILE"), InlineData("archive.tar.gz", "GZ"), InlineData("a.verylong", "FILE"), InlineData(".gitignore", "FILE"), InlineData("a.", "FILE")]
    public void Labels(string path, string label) => Assert.Equal(label, Files.Label(path));

    [Theory]
    [InlineData(0, 200, 240, 47), InlineData(1, 40, 98, 126), InlineData(1, 90, 130, 126), InlineData(2, 90, 164, 126), InlineData(4, 140, 296, 126), InlineData(5, 140, 230, 208), InlineData(6, 140, 230, 208), InlineData(7, 140, 296, 208), InlineData(8, 140, 296, 208), InlineData(9, 140, 230, 290), InlineData(10, 140, 296, 290), InlineData(12, 140, 296, 290)]
    public void The_shelf_is_as_big_as_its_files(int files, double line, double w, double h) => Assert.Equal(new ItemSize(w, h), ShelfPanel.Fit(files, line));
}
