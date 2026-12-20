namespace SmartSidebar.Tests;

public sealed class CountdownTests
{
    double now = 1000;
    readonly Countdown t;
    public CountdownTests() => t = new(() => now);

    [Fact]
    public void Starts_at_12_minutes_and_not_active()
    {
        Assert.Equal((720, 720, false, false), (t.Set, t.Left, t.Running, t.Active));
        now += 100;
        Assert.Equal(720, t.Left);
        Assert.False(t.Finish());
    }

    [Fact]
    public void Counts_down_pauses_and_goes_on()
    {
        t.Toggle(); now += 20;
        Assert.Equal((700.0, true, true), (t.Left, t.Running, t.Active));
        t.Toggle(); now += 500;
        Assert.Equal((700.0, false, true), (t.Left, t.Running, t.Active));
        t.Toggle(); now += 10;
        Assert.Equal(690, t.Left);
        t.Reset(); now += 10;
        Assert.Equal((720.0, false, false), (t.Left, t.Running, t.Active));
    }

    [Fact]
    public void Finishes_once_and_is_ready_to_go_again()
    {
        t.Toggle(); now += 719.9;
        Assert.False(t.Finish());
        now += 0.1;
        Assert.True(t.Finish());
        Assert.False(t.Finish());
        Assert.Equal((720.0, false, false), (t.Left, t.Running, t.Active));
    }

    [Fact]
    public void PC_slept_past_the_end()
    {
        t.Toggle(); now += 8 * 3600;
        Assert.Equal(0, t.Left);
        Assert.True(t.Finish());
    }

    [Fact]
    public void PC_slept_for_a_part_of_it()
    {
        t.Toggle(); now += 600;
        Assert.Equal(120, t.Left);
        Assert.False(t.Finish());
    }

    [Theory] // buttons go to the next multiple of 5 minutes, scrolling moves by 1
    [InlineData(12, 15, 10), InlineData(15, 20, 10), InlineData(1, 5, 1), InlineData(5, 10, 1), InlineData(118, 120, 115), InlineData(120, 120, 115)]
    public void Plus_and_minus(int minutes, int plus, int minus)
    {
        t.Choose(minutes * 60); t.Plus(); Assert.Equal(plus * 60, t.Set);
        t.Choose(minutes * 60); t.Minus(); Assert.Equal(minus * 60, t.Set);
    }

    [Fact]
    public void Scrolling_stays_between_1_minute_and_2_hours_and_does_nothing_while_active()
    {
        t.Scroll(1); Assert.Equal(13 * 60, t.Left);
        t.Scroll(-100); Assert.Equal(60, t.Left);
        t.Scroll(500); Assert.Equal(7200, t.Left);
        t.Toggle(); now += 5; t.Scroll(-3);
        Assert.Equal(7195, t.Left);
        t.Toggle(); t.Scroll(-3);
        Assert.Equal(7195, t.Left);
    }

    [Fact]
    public void A_touchpads_tiny_steps_add_up_to_whole_minutes()
    {
        var t = new Countdown(() => 0);
        for (int i = 0; i < 10; i++) t.Scroll(0.125);
        Assert.Equal(13 * 60, t.Left);
        t.Scroll(-0.5); // the other way starts from nothing
        Assert.Equal(13 * 60, t.Left);
        t.Scroll(-0.5);
        Assert.Equal(12 * 60, t.Left);
        t.Scroll(2);
        Assert.Equal(14 * 60, t.Left);
    }
}
