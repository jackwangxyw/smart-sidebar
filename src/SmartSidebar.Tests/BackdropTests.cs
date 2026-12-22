using Xunit;

namespace SmartSidebar.Tests;

public class BackdropTests
{
    internal static byte[] Pixels(params (int Hex, int Count)[] colors) =>
        [.. colors.SelectMany(c => Enumerable.Repeat(new[] { (byte)c.Hex, (byte)(c.Hex >> 8), (byte)(c.Hex >> 16), (byte)255 }, c.Count)).SelectMany(p => p)];

    [Theory]
    [InlineData(0x000000, true)]
    [InlineData(0x0d1117, true)] // GitHub dark
    [InlineData(0x1e1e1e, true)] // VS Code
    [InlineData(0x2b2b2b, true)] // Windows' own dark windows
    [InlineData(0x313338, true)] // Discord
    [InlineData(0x2c55c4, false)] // the blue in the banner
    [InlineData(0x808080, false)]
    [InlineData(0xffffff, false)]
    public void Only_dark_colors_get_the_line(int color, bool line)
    {
        double light = Backdrop.Light(Pixels((color, 50)));
        Assert.Equal(line, Backdrop.Line(light, false));
        Assert.Equal(line, Backdrop.Line(light, true)); // these are clear either way
    }

    [Fact]
    public void In_between_it_stays_how_it_was()
    {
        double light = Backdrop.Light(Pixels((0x404040, 50)));
        Assert.True(Backdrop.Line(light, true));
        Assert.False(Backdrop.Line(light, false));
    }

    [Fact]
    public void Light_goes_from_0_to_1()
    {
        Assert.Equal(0, Backdrop.Light(Pixels((0, 3))), 6);
        Assert.Equal(1, Backdrop.Light(Pixels((0xffffff, 3))), 6);
        Assert.Equal(0.2126, Backdrop.Light(Pixels((0xff0000, 3))), 4); // red, not blue: Windows gives blue first
    }

    [Theory]
    [InlineData(0x313338, 0xdbdee1, 10)] // Discord
    [InlineData(0x2b2b2b, 0xffffff, 10)]
    [InlineData(0x0d1117, 0xe6edf3, 25)]
    [InlineData(0x1e1e1e, 0xd4d4d4, 25)]
    public void Text_beside_the_bar_doesnt_count(int page, int text, int percent)
    {
        double light = Backdrop.Light(Pixels((page, 100 - percent), (text, percent)));
        Assert.True(Backdrop.Line(light, false));
        Assert.False(Backdrop.Line(Backdrop.Light(Pixels((text, 100 - percent), (page, percent))), true)); // dark text on a light page
    }

    [Fact]
    public void White_text_on_a_dark_page_is_still_dark_but_half_a_bright_window_isnt()
    {
        Assert.True(Backdrop.Line(Backdrop.Light(Pixels((0x0d1117, 98), (0xe6edf3, 2))), false));
        Assert.False(Backdrop.Line(Backdrop.Light(Pixels((0x0d1117, 50), (0xffffff, 50))), true));
    }

    [Fact]
    public void The_pixels_it_looks_at_are_beside_the_widest_part()
    {
        var m = new Motion([.. Enumerable.Repeat(new ItemSize(160, 94), 6)], 1440, 0.5);
        for (int i = 0; i < 300; i++) m.Frame(1 / 60.0);
        var screen = new Screen("", true, 0, 0, 2560, 1440, 1);
        var right = Backdrop.Beside(m.Body(), screen, Side.Right); var left = Backdrop.Beside(m.Body(), screen, Side.Left);
        double wide = m.Body().Max(s => s.W);
        Assert.True(right.Right <= 2560 - wide - 3 && right.Right > 2560 - wide - 8, $"{right.Right} {wide}");
        Assert.True(left.Left >= wide + 3 && left.Left < wide + 8, $"{left.Left} {wide}");
        Assert.Equal((right.Top, right.Bottom), (left.Top, left.Bottom));
        Assert.InRange(right.Top, (int)m.Bar.Top - 1, (int)m.Bar.Top + 1);
        Assert.True(right.Right > right.Left && left.Right > left.Left);
    }
}
