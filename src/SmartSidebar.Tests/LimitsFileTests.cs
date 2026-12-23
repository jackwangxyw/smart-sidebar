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

    // ---------- answers from ClaudeUsage: how it is right now, and when that was ----------

    bool Answer(double at, (double Used, double Resets)? five, (double Used, double Resets)? week, string? account = "me")
    {
        var limits = new JsonObject();
        if (five is { } f) limits["five_hour"] = new JsonObject { ["used_percentage"] = f.Used, ["resets_at"] = f.Resets };
        if (week is { } w) limits["seven_day"] = new JsonObject { ["used_percentage"] = w.Used, ["resets_at"] = w.Resets };
        if (LimitsFile.Update(file, limits, account, at, Math.Max(at, now)) is not { } to) return false;
        file = to;
        return true;
    }
    double At => (double)JsonNode.Parse(file!)!["at"]!;

    [Fact]
    public void An_answer_counts_even_without_a_file()
    {
        Assert.True(Answer(2000, (55.8, 5000), (7.4, 9000)));
        Assert.Equal((55.8, 7.4), Shown);
        Assert.Equal(2000, At);
    }

    [Fact]
    public void The_same_numbers_again_make_them_new_again()
    {
        Reply(Status(40, 20));
        Assert.True(Answer(2000, (40, 5000), (20, 9000)));
        Assert.Equal((40, 20), Shown);
        Assert.Equal(2000, At);
    }

    // Without a connection Claude Code answers with what it got last time.
    [Fact]
    public void An_answer_older_than_what_we_have_is_ignored()
    {
        Reply(Status(40, 20)); // at 1001
        Assert.False(Answer(1000, (90, 5000), (80, 9000)));
        Assert.False(Answer(1001, (90, 5000), (80, 9000)));
        Assert.Equal((40, 20), Shown);
    }

    [Fact]
    public void A_limit_reset_shows_before_the_next_message()
    {
        Reply(Status(60, 98));
        Assert.True(Answer(2000, null, (0, 9000)));
        Assert.Equal((null, 0), Shown);
        Assert.False(Reply(Status(60, 98))); // an idle session from before it
        Assert.Equal((null, 0), Shown);
        Assert.True(Reply(Status(1, 0, fiveResets: 7000))); // the first message after it
        Assert.Equal((1, 0), Shown);
    }

    [Fact]
    public void A_limit_reset_that_keeps_the_end_times_stays()
    {
        Reply(Status(95, 98));
        Assert.True(Answer(2000, (3, 5000), (0, 9000)));
        Assert.False(Reply(Status(95, 98)));
        Assert.Equal((3, 0), Shown);
        Assert.True(Answer(3000, (6, 5000), (1, 9000)));
        Assert.Equal((6, 1), Shown);
        Assert.False(Reply(Status(95, 98)));
        Assert.True(Reply(Status(1, 2, fiveResets: 23000)));
        Assert.Equal((1, 2), Shown);
    }

    [Fact]
    public void A_new_week_isnt_a_limit_reset()
    {
        Reply(Status(40, 98));
        Assert.True(Answer(2000, (41, 5000), (0, 19000)));
        Assert.True(Reply(Status(43, 1, weekResets: 19000)));
        Assert.Equal((43, 1), Shown);
    }

    [Fact]
    public void Another_account_can_sign_in_after_a_limit_reset()
    {
        Reply(Status(60, 98));
        Answer(2000, null, (0, 9000));
        Assert.True(Reply(Status(20, 30, 4000, 8000), "other"));
        Assert.Equal((20, 30), Shown);
    }

    [Fact]
    public void Numbers_from_when_the_clock_was_ahead_dont_win()
    {
        now = 90000;
        Reply(Status(40, 20));
        now = 1000;
        Assert.True(Answer(1000, (50, 5000), (21, 9000)));
        Assert.Equal((50, 21), Shown);
        Assert.Equal(1000, At);
    }

    // The status line can be a moment ahead. Going back from 90 to 89.8 would warn a second time.
    [Fact]
    public void An_answer_that_lags_a_little_doesnt_go_back()
    {
        Reply(Status(90, 20));
        Assert.True(Answer(2000, (89.8, 5000), (19.5, 9000)));
        Assert.Equal((90, 20), Shown);
        Assert.True(Answer(3000, (88, 5000), (20.4, 9000)));
        Assert.Equal((88, 20.4), Shown);
        Assert.True(Answer(4000, (87.9, 5001), (20.4, 9000))); // another window
        Assert.Equal((87.9, 20.4), Shown);
    }

    [Fact]
    public void The_status_line_goes_on_from_an_answer()
    {
        Answer(900, (55.8, 5000), (7.4, 9000));
        Assert.False(Reply(Status(55, 7))); // rounded down
        Assert.True(Reply(Status(56, 7)));
        Assert.Equal((56, 7), Shown); // the week shows as 7% either way
    }

    [Fact]
    public void An_answer_for_another_account_starts_over()
    {
        Reply(Status(90, 80));
        Assert.True(Answer(500, (5, 6000), (7, 9500), "other")); // when the other account's numbers came doesn't matter
        Assert.Equal((5, 7), Shown);
        Assert.False(Reply(Status(95, 85), "other")); // an idle session that still has the first account's numbers
        Assert.Equal((5, 7), Shown);
    }
}
