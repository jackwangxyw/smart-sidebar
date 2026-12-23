using System.Text.Json.Nodes;

namespace SmartSidebar.Tests;

public sealed class LimitsFileTests
{
    string? file;
    double now = 1000;

    static string Status(double five, double week, double fiveResets = 5000, double weekResets = 9000) => new JsonObject
    {
        ["model"] = new JsonObject(),
        ["rate_limits"] = new JsonObject
        {
            ["five_hour"] = new JsonObject { ["used_percentage"] = five, ["resets_at"] = fiveResets },
            ["seven_day"] = new JsonObject { ["used_percentage"] = week, ["resets_at"] = weekResets },
        },
    }.ToJsonString();

    bool Reply(string status, string? account = "me")
    {
        if (LimitsFile.Merge(file, status, account, ++now) is not { } to) return false;
        file = to;
        return true;
    }
    (double?, double?) Shown => Limits.FromClaude(file!) is { } l ? (l.Five?.Percent, l.Week?.Percent) : (null, null);

    [Fact]
    public void Only_goes_up_within_a_window()
    {
        Assert.True(Reply(Status(40, 20)));
        Assert.Equal((40, 20), Shown);
        Assert.False(Reply(Status(30, 20))); // an idle session
        Assert.True(Reply(Status(40, 21))); // too little for the 5-hour one to show
        Assert.True(Reply(Status(45, 21)));
        Assert.Equal((45, 21), Shown);
        Assert.False(Reply(Status(45, 20)));
        Assert.False(Reply(Status(45, 21))); // nothing new, so the file stays as it is
    }

    // Seen on 2026-12-22 after a limit reset: the week starts over but still ends at the same time. The 5-hour window tells which reply is newer.
    [Fact]
    public void A_reset_week_that_ends_at_the_same_time_starts_over()
    {
        Reply(Status(16, 98, 1798011000, 1798228800));
        Assert.True(Reply(Status(1, 0, 1798012200, 1798228800)));
        Assert.Equal((1, 0), Shown);
        Assert.False(Reply(Status(16, 98, 1798011000, 1798228800))); // an idle session from before it
        Assert.Equal((1, 0), Shown);
    }

    [Fact]
    public void A_week_that_got_stuck_is_right_again_after_the_next_reply()
    {
        file = """{"five_hour":{"used_percentage":1,"resets_at":1798012200},"at":1797994513.992,"seven_day":{"used_percentage":98,"resets_at":1798228800},"account":"me"}""";
        Assert.True(Reply(Status(2, 0, 1798012200, 1798228800)));
        Assert.Equal((2, 0), Shown);
    }

    [Fact]
    public void A_new_window_starts_lower_and_old_ones_dont_come_back()
    {
        Reply(Status(90, 20));
        Assert.True(Reply(Status(3, 21, fiveResets: 23000)));
        Assert.Equal((3, 21), Shown);
        Assert.False(Reply(Status(95, 20)));
        Assert.Equal((3, 21), Shown);
    }

    [Fact]
    public void Another_account_starts_over()
    {
        Reply(Status(90, 80));
        Assert.True(Reply(Status(5, 7, 6000, 9500), "other"));
        Assert.Equal((5, 7), Shown);
        Assert.False(Reply(Status(95, 85), "other")); // an idle session that still has the first account's numbers
        Assert.Equal((5, 7), Shown);
        Reply(Status(90, 80), "me");
        Assert.Equal((90, 80), Shown); // and back
    }

    [Fact]
    public void Switching_accounts_forgets_the_old_numbers_before_new_ones_come()
    {
        Reply(Status(90, 80));
        Assert.True(Reply("{}", "other"));
        Assert.Equal((null, null), Shown);
    }

    [Fact]
    public void An_unknown_account_is_the_same_one()
    {
        Reply(Status(90, 80));
        Assert.False(Reply(Status(50, 80), null));
        Assert.Equal((90, 80), Shown);
    }

    [Theory, InlineData("what"), InlineData("[]"), InlineData("null"), InlineData("""{"five_hour":7}"""), InlineData("""{"five_hour":{"used_percentage":"a"},"account":3}""")]
    public void A_damaged_file_is_replaced(string damaged)
    {
        file = damaged;
        Assert.True(Reply(Status(40, 20)));
        Assert.Equal((40, 20), Shown);
    }

    [Theory, InlineData(""), InlineData("what"), InlineData("[]"), InlineData("null"), InlineData("{}"), InlineData("""{"rate_limits":null}"""), InlineData("""{"rate_limits":[]}"""),
        InlineData("""{"rate_limits":{"five_hour":{"used_percentage":null,"resets_at":5}}}"""), InlineData("""{"rate_limits":{"five_hour":{"used_percentage":"5","resets_at":"x"}}}"""), InlineData("""{"rate_limits":{"five_hour":3}}""")]
    public void Nothing_usable_changes_nothing(string status)
    {
        Reply(Status(40, 20));
        Assert.False(Reply(status));
        Assert.Equal((40, 20), Shown);
    }

    [Fact]
    public void Reads_what_the_old_script_saved()
    {
        file = """{"five_hour": {"used_percentage": 4, "resets_at": 5000}, "at": 900.5, "seven_day": {"used_percentage": 44, "resets_at": 9000}, "account": "me"}""";
        Assert.False(Reply(Status(4, 44)));
        Assert.True(Reply(Status(6, 44)));
        Assert.Equal((6, 44), Shown);
    }
}
