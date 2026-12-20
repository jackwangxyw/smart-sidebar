using System.IO;

namespace SmartSidebar.Tests;

public sealed class SettingsTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("smart-sidebar-test-").FullName;
    string FilePath => Path.Combine(folder, "deeper", "settings.json");
    string DamagedPath => Path.Combine(folder, "deeper", "settings.damaged.json");
    public void Dispose() => Directory.Delete(folder, true);

    void Write(string text) { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); File.WriteAllText(FilePath, text); }

    [Fact]
    public void Missing_file_means_defaults_and_is_not_damage()
    {
        var s = Settings.Load(FilePath, out bool damaged);
        Assert.Equal(new Settings(Side.Right, 0.5, null), s);
        Assert.False(damaged);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void Saves_and_loads_back_the_same()
    {
        var s = new Settings(Side.Left, 0.75, @"\\?\DISPLAY#DELD1B9#5&2c0&0&UID4352#{e6f07b5f}");
        s.Save(FilePath);
        (s with { Up = 0.25 }).Save(FilePath); // over an existing file
        Assert.Equal(s with { Up = 0.25 }, Settings.Load(FilePath, out bool damaged));
        Assert.False(damaged);
        Assert.Equal([FilePath], Directory.GetFiles(Path.GetDirectoryName(FilePath)!)); // no temporary file left
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"side\":\"ri")]
    [InlineData("{\"side\":\"top\"}")]
    [InlineData("{\"side\":7}")]
    [InlineData("{\"up\":\"high\"}")]
    [InlineData("{\"up\":-0.1}")]
    [InlineData("{\"up\":1.5}")]
    [InlineData("\0\0\0\0")]
    public void Damaged_file_is_kept_aside_and_defaults_used(string text)
    {
        Write(text);
        Assert.Equal(new Settings(), Settings.Load(FilePath, out bool damaged));
        Assert.True(damaged);
        Assert.Equal(text, File.ReadAllText(DamagedPath));
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public void Second_damaged_file_replaces_the_first()
    {
        Write("one"); Settings.Load(FilePath, out _);
        Write("two"); Settings.Load(FilePath, out bool damaged);
        Assert.True(damaged);
        Assert.Equal("two", File.ReadAllText(DamagedPath));
    }

    [Fact]
    public void Missing_and_unknown_entries_are_fine()
    {
        Write("{\"side\":\"left\",\"fromANewerVersion\":true}");
        Assert.Equal(new Settings(Side.Left), Settings.Load(FilePath, out bool damaged));
        Assert.False(damaged);
    }
}
