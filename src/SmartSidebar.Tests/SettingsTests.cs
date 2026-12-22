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

    [Fact]
    public void Says_so_when_another_program_has_the_file_open()
    {
        var s = new Settings(Up: 0.25);
        Assert.True(s.Save(FilePath));
        using (File.OpenRead(FilePath)) Assert.False((s with { Up = 0.75 }).Save(FilePath));
        Assert.Equal(s, Settings.Load(FilePath, out _)); // still the old one, whole
        Assert.True((s with { Up = 0.75 }).Save(FilePath));
        Assert.Equal(0.75, Settings.Load(FilePath, out _).Up);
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
    [InlineData("{\"ringSeconds\":-1}")]
    [InlineData("{\"musicWheel\":\"loud\"}")]
    [InlineData("{\"musicWheel\":1}")]
    [InlineData("{\"barWidth\":3.9}")]
    [InlineData("{\"barWidth\":12.1}")]
    [InlineData("{\"barLength\":79}")]
    [InlineData("{\"barLength\":261}")]
    [InlineData("{\"barLength\":\"long\"}")]
    [InlineData("{\"order\":[\"radio\"]}")]
    [InlineData("{\"folders\":[null]}")]
    [InlineData("{\"shelf\":[\"a\",null]}")]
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
    public void Every_setting_survives_a_restart()
    {
        var s = new Settings(Side.Left, 0.3, "m", false, [ItemId.Timer, ItemId.Music], [ItemId.Codex], false, false, [@"D:\parts"], [@"C:\a b.txt", @"C:\c\u00e9.pdf"], 0, false, true, MusicWheel.Volume, 4, 260);
        s.Save(FilePath);
        var back = Settings.Load(FilePath, out bool damaged);
        Assert.False(damaged);
        Assert.Equivalent(s, back, strict: true);
    }

    [Fact]
    public void Music_wheel_scrubs_and_the_bar_keeps_its_size_until_changed()
    {
        Write("{\"side\":\"left\"}"); // a file from before these settings
        var s = Settings.Load(FilePath, out bool damaged);
        Assert.False(damaged);
        Assert.Equal((MusicWheel.Scrub, 6.0, 130.0), (s.MusicWheel, s.BarWidth, s.BarLength));
    }

    [Theory, InlineData(4, 80), InlineData(12, 260), InlineData(7.5, 133.3)]
    public void Bar_sizes_at_and_inside_the_limits_load(double width, double length)
    {
        Write($"{{\"barWidth\":{width},\"barLength\":{length}}}");
        var s = Settings.Load(FilePath, out bool damaged);
        Assert.False(damaged);
        Assert.Equal((width, length), (s.BarWidth, s.BarLength));
    }

    [Fact]
    public void Order_has_every_item_exactly_once()
    {
        Assert.Equal(Enum.GetValues<ItemId>(), new Settings().FullOrder);
        Assert.Equal([ItemId.Timer, ItemId.Music, ItemId.Claude, ItemId.Codex, ItemId.System, ItemId.Shelf], new Settings(Order: [ItemId.Timer, ItemId.Music, ItemId.Timer]).FullOrder);
    }

    [Fact]
    public void Moving_an_item()
    {
        var s = new Settings().MoveItem(ItemId.Timer, 0);
        Assert.Equal([ItemId.Timer, ItemId.Music, ItemId.Claude, ItemId.Codex, ItemId.System, ItemId.Shelf], s.FullOrder);
        s = s.MoveItem(ItemId.Timer, 2);
        Assert.Equal([ItemId.Music, ItemId.Claude, ItemId.Timer, ItemId.Codex, ItemId.System, ItemId.Shelf], s.FullOrder);
        Assert.Equal(ItemId.Music, s.MoveItem(ItemId.Music, 99).FullOrder[^1]);
        Assert.Equal(s.FullOrder, s.MoveItem(ItemId.Claude, 1).FullOrder);
    }

    [Fact]
    public void Turning_items_off_and_on()
    {
        var s = new Settings().Turn(ItemId.Codex, false).Turn(ItemId.Codex, false).Turn(ItemId.Music, false);
        Assert.Equal((false, false, true), (s.IsOn(ItemId.Codex), s.IsOn(ItemId.Music), s.IsOn(ItemId.Claude)));
        s = s.Turn(ItemId.Codex, true);
        Assert.Equal((true, false), (s.IsOn(ItemId.Codex), s.IsOn(ItemId.Music)));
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
