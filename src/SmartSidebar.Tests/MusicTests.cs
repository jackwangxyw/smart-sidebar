using System.IO;
using System.Windows.Media;

namespace SmartSidebar.Tests;

public sealed class MusicTests
{
    double now = 500;
    readonly Player p;
    public MusicTests() => p = new(() => now) { Track = new("t", "a", 200, null, Colors.Red) };

    [Fact]
    public void Runs_on_by_itself_while_playing_and_stops_at_the_end()
    {
        p.Position = 10; now += 5;
        Assert.Equal(10, p.Position);
        p.Playing = true; now += 5;
        Assert.Equal(15, p.Position);
        p.Playing = false; now += 5;
        Assert.Equal(15, p.Position);
        p.Playing = true; now += 1000;
        Assert.Equal(200, p.Position);
    }

    [Fact]
    public void Unknown_length_just_keeps_counting()
    {
        p.Track = p.Track! with { Length = 0 };
        p.Playing = true; now += 1000;
        Assert.Equal(1000, p.Position);
    }

    // Apple Music only says whole seconds, about once a second. Following that would make the bar stutter.
    [Fact]
    public void Small_differences_are_rounding_big_ones_are_real()
    {
        p.Playing = true; now += 5; p.Position = 50.9;
        p.Report(50, 0.2);
        Assert.Equal(50.9, p.Position, 1e-9);
        p.Report(49, 0.5);
        Assert.Equal(50.9, p.Position, 1e-9); // 1.4 s off
        p.Report(90, 1);
        Assert.Equal(91, p.Position, 1e-9); // jumped in Apple Music, and the report is a second old
        p.Playing = false; now += 100;
        p.Report(30, 60);
        Assert.Equal(30, p.Position, 1e-9); // paused: its age means nothing
    }

    // Paused, Apple Music keeps repeating the report from before the jump until it plays again.
    [Fact]
    public void Reports_from_before_a_jump_never_count()
    {
        p.Position = 45;
        p.SeekTo(65);
        now += 60; p.Report(45, 61);
        Assert.Equal(65, p.Position);
        p.Report(70, 1); // from after it
        Assert.Equal(70, p.Position);
    }

    // Paused, Apple Music says the new place and 20 ms later the old one again, though it did jump.
    [Fact]
    public void A_report_made_right_after_a_jump_never_counts()
    {
        p.Position = 6;
        p.SeekTo(100);
        now += 0.16; p.Report(6, 0);
        now += 10; p.Report(6, 10);
        Assert.Equal(100, p.Position);
    }

    [Fact]
    public void Reports_right_after_seeking_are_still_about_the_old_place()
    {
        p.Playing = true; p.Position = 50;
        p.SeekTo(120);
        Assert.Equal(120, p.Position);
        now += 1; p.Report(51, 0);
        Assert.Equal(121, p.Position);
        now += 1.5; p.Report(52, 0); // it never went there
        Assert.Equal(52, p.Position);
    }

    [Fact]
    public void New_track_starts_where_it_is_reported()
    {
        p.Playing = true; p.Position = 150; p.SeekTo(160);
        p.Change(new("n", "a", 100, null, Colors.Red), 1, 0.5);
        Assert.Equal(1.5, p.Position);
        p.Change(p.Track! with { Accent = Colors.Blue }, 1, 0.5); // only the cover came in later
        now += 10; p.Change(p.Track! with { Accent = Colors.Green }, 0, 0);
        Assert.Equal(11.5, p.Position);
    }

    // A podcast or a video at 1.5x: the player only says where it is now and then, and it's further each time.
    [Fact]
    public void Runs_at_the_speed_it_plays()
    {
        p.Playing = true; p.Position = 10; p.Rate = 1.5; now += 10;
        Assert.Equal(25, p.Position);
        p.Report(20, 4); // 20 + 4 * 1.5 = 26
        Assert.Equal(25, p.Position);
        p.Report(100, 10);
        Assert.Equal(115, p.Position);
        p.Rate = 1; now += 10; // back to normal, from where it was
        Assert.Equal(125, p.Position);
        p.Change(new("n", "a", 100, null, Colors.Red), 10, 2);
        Assert.Equal(12, p.Position);
    }

    [Fact]
    public void A_jump_the_player_refused_is_taken_back()
    {
        p.Position = 45;
        p.SeekTo(65);
        now += 0.1; p.Refused();
        Assert.Equal(45, p.Position);
        p.Playing = true; p.SeekTo(100); now += 2; p.Refused(); // it went on playing meanwhile
        Assert.Equal(47, p.Position);
    }

    // Many players only say where they are when something happens. What they said before a pause says nothing about after it.
    [Fact]
    public void Reports_from_before_a_pause_or_a_new_speed_dont_count()
    {
        p.Playing = true; p.Position = 60; now += 20;
        p.Playing = false;
        p.Report(60, 20);
        Assert.Equal(80, p.Position);
        now += 600; p.Playing = true; now += 1;
        p.Report(60, 621);
        Assert.Equal(81, p.Position);
        p.Rate = 2; now += 1;
        p.Report(60, 622);
        Assert.Equal(83, p.Position);
        p.Report(120, 0.5); // from after it
        Assert.Equal(121, p.Position);
    }

    [Theory, InlineData(0.6, 5, 0), InlineData(0.6, -5, 0), InlineData(200, 500, 199), InlineData(200, -5, 0)]
    public void Jumps_stay_inside_the_song(double length, double to, double expected)
    {
        p.Track = p.Track! with { Length = length };
        p.SeekTo(to);
        Assert.Equal(expected, p.Position);
    }

    [Theory]
    [InlineData("", null, null, null)]
    [InlineData("a", null, null, "a")]
    [InlineData("a b", "b", null, "b")] // nothing plays: the one Windows' own media keys would start
    [InlineData("a b", "b", "a", "a")] // nothing plays: stays where it was
    [InlineData("a B", "a", "a", "B")] // another one starts
    [InlineData("A B", "B", "A", "B")] // both play: the newest, which is Windows' current one
    [InlineData("A B c", "c", "A", "A")] // Windows' current one is paused: stays on the one that plays
    [InlineData("b c", "c", "a", "c")] // the one it followed closed
    [InlineData("A a", "a", "a", "A")] // two from the same app
    [InlineData("a b", "gone", "gone", "a")]
    public void Follows_whatever_plays(string players, string? current, string? last, string? expected)
    {
        (string Id, bool Playing)[] all = [.. players.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(x => (x.ToLowerInvariant(), char.IsUpper(x[0])))];
        int at = NowPlaying.Pick(all, current?.ToLowerInvariant(), last?.ToLowerInvariant());
        Assert.Equal(expected, at < 0 ? null : players.Split(' ')[at]);
    }

    // YouTube gives Windows the title of the video under the mouse while another one plays. The length and the window's title stay those of the one that plays.
    // sure: a window has shown the shown title before.
    [Theory]
    [InlineData("A", false, "B", 100, "A - YouTube - Google Chrome", "A")]
    [InlineData("A", false, "B", 100, "(3) A - YouTube \u2014 Mozilla Firefox", "A")]
    [InlineData("A", false, "B", 100, "Mail - Google Chrome|A - YouTube and 2 more pages - Personal - Microsoft Edge", "A")]
    [InlineData("A", false, "B", 99.6, "A - YouTube - Google Chrome", "A")] // it's rounded until the video has loaded
    [InlineData("A", false, "B", 100, "A - YouTube und 2 weitere Seiten - Edge", "A")] // other languages
    [InlineData("(2024) Best of", false, "B", 100, "(2024) Best of - YouTube - Google Chrome", "(2024) Best of")] // not the number of notifications
    [InlineData("(2024) Best of", false, "B", 100, "(3) (2024) Best of - YouTube - Google Chrome", "(2024) Best of")]
    [InlineData("A  B", false, "C", 100, "A B - YouTube - Google Chrome", "A  B")] // window titles have single spaces
    [InlineData("A\u3000B", false, "C", 100, "A\u3000B - YouTube - Google Chrome", "A\u3000B")] // but Japanese ones stay
    [InlineData("Movie Trailer", false, "Trailer", 100, "Movie Trailer - YouTube - Google Chrome", "Movie Trailer")]
    [InlineData("On - YouTube", false, "B", 100, "On - YouTube - YouTube - Google Chrome", "On - YouTube")]
    [InlineData("A", true, "B", 100, "Mail - Google Chrome", "A")] // went to another tab after pointing at B
    [InlineData("A", true, "B", 100, "YouTube - Google Chrome", "A")] // the small player on YouTube's own pages
    [InlineData("A", true, "B", 100, "cats - YouTube - Google Chrome", "A")]
    [InlineData("A", false, "A", 100, "A - YouTube - Google Chrome", "A")]
    [InlineData("A", false, "B", 200, "A - YouTube - Google Chrome", "B")] // another video or website plays, the window may be late or a different one
    [InlineData("A", true, "B", 200, "Mail - Google Chrome", "B")] // the one that was pointed at came next, in a tab that isn't shown
    [InlineData("A", true, "B", 0, "A - YouTube - Google Chrome", "B")] // a livestream started
    [InlineData("A", true, "B  C", 100, "B C - YouTube - Google Chrome", "B  C")] // just as long
    [InlineData("A", true, "B\u3000C", 100, "(12) B\u3000C - YouTube - Google Chrome", "B\u3000C")]
    [InlineData("A", false, "B", 100, "Mail - Google Chrome", "B")]
    [InlineData("A", false, "B", 100, "A - Spotify", "B")]
    [InlineData("A", false, "B", 100, "A - YouTube Music - Google Chrome", "B")]
    [InlineData("A", false, "B", 100, "", "B")]
    // The sidebar was started after pointing at one, so what it shows was never right. It waits a moment, another website may give its new length later than its title.
    [InlineData("RAV4", false, "FiiO", 100, "This Cooler is Impossible - YouTube - Google Chrome", "RAV4")]
    [InlineData("RAV4", false, "RAV4", 100, "Cooler - YouTube - Google Chrome", "RAV4")]
    [InlineData("RAV4", false, "FiiO", 200, "Cooler - YouTube - Google Chrome", "FiiO")]
    public void Knows_which_video_plays(string shown, bool sure, string title, double length, string windows, string expected) =>
        Assert.Equal(expected, YouTube.Playing(title, length, new(shown, "a", 100, null, Colors.Red), sure, true, windows.Split('|')));

    [Fact]
    public void Only_a_browser_gets_its_title_from_a_window()
    {
        string[] windows = ["Cooler - YouTube - Google Chrome"];
        Assert.Equal("Song 2", YouTube.Playing("Song 2", 100, new("Song 1", "a", 100, null, Colors.Red), false, false, windows));
        Assert.Equal("Song", YouTube.Playing("Song", 100, null, false, true, windows)); // the first thing it sees
        Assert.Equal("Song 2", YouTube.Playing("Song 2", 0, new("Song 1", "a", 0, null, Colors.Red), false, true, windows)); // a radio station
        Assert.Equal("Live", YouTube.Playing("B", 0, new("Live", "a", 0, null, Colors.Red), true, true, ["Live - YouTube - Google Chrome"]));
        Assert.Equal("Live", YouTube.Playing("B", 0, new("Live", "a", 0, null, Colors.Red), true, true, ["Mail - Google Chrome"]));
    }

    [Theory]
    [InlineData("Mail - Google Chrome|(3) Cooler - YouTube - Google Chrome|Fan - YouTube - Google Chrome", "Cooler")] // that's where the mouse is
    [InlineData("YouTube - Google Chrome", null)]
    [InlineData("Song - YouTube Music - Google Chrome", null)]
    [InlineData("", null)]
    public void The_video_page_in_front(string windows, string? expected) => Assert.Equal(expected, YouTube.Front(windows.Split('|')));

    [Theory]
    [InlineData("Chrome", true)]
    [InlineData("MSEdge", true)]
    [InlineData("308046B0AF4A39CB", true)] // Firefox
    [InlineData("AppleInc.AppleMusicWin_nzyj5cx40ttqa!App", false)]
    [InlineData("Spotify.exe", false)]
    public void Browsers_make_up_their_id(string id, bool expected) => Assert.Equal(expected, PlayerApp.MaybeBrowser(id));

    [Fact]
    public void A_player_that_never_said_where_it_is_starts_at_zero()
    {
        var clock = new DateTimeOffset(2026, 12, 21, 18, 0, 0, TimeSpan.FromHours(-8));
        Assert.Equal(12, NowPlaying.Age(clock.AddSeconds(-12), clock));
        Assert.Equal(0, NowPlaying.Age(clock.AddSeconds(1), clock)); // its clock runs ahead a bit
        Assert.Null(NowPlaying.Age(default, clock));
        Assert.Null(NowPlaying.Age(DateTimeOffset.FromFileTime(0), clock)); // what Windows gives when there's nothing
    }

    // What asking a player that's closing, hangs or has a broken file can end in.
    [Theory]
    [InlineData(0x800706BA)] // its process is gone
    [InlineData(0x80010108)]
    [InlineData(0x80070015)]
    [InlineData(0x80070002)] // file not found
    [InlineData(0x80070005)] // access denied
    [InlineData(0x80000013)] // closed
    [InlineData(0x800704C7)] // canceled
    public void A_player_that_fails_is_expected(uint error) => Assert.True(NowPlaying.Expected(WinRT.ExceptionHelpers.GetExceptionForHR((int)error)));

    [Fact]
    public void A_mistake_of_ours_isnt() => Assert.False(NowPlaying.Expected(new NullReferenceException()));

    // Two windows of one app have the same id.
    [Theory]
    [InlineData("a a", 1, 1)] // the second was paused: stays there
    [InlineData("a A", 0, 1)]
    [InlineData("A A", 1, 1)]
    [InlineData("a a", -1, 0)] // the list is new, only the id is known
    public void Tells_two_players_of_one_app_apart(string players, int lastAt, int expected) =>
        Assert.Equal(expected, NowPlaying.Pick([.. players.Split(' ').Select(x => ("a", x == "A"))], "a", "a", lastAt));

    [Theory]
    [InlineData(@"C:\Program Files\Google\Chrome\Application\chrome_proxy.exe", @"C:\Program Files\Google\Chrome\Application\chrome.exe")] // a website installed as an app
    [InlineData(@"C:\Edge\msedge_proxy.exe", @"C:\Edge\msedge.exe")]
    [InlineData(@"C:\Edge\msedge.exe", @"C:\Edge\msedge.exe")]
    public void The_sound_of_an_installed_website_comes_from_the_browser(string shortcut, string plays) => Assert.Equal(plays, PlayerApp.Plays(shortcut));

    [Theory]
    [InlineData(-0.000001, 0)] // a livestream in Chrome
    [InlineData(0, 0)]
    [InlineData(213.5, 213.5)]
    public void A_length_below_zero_is_no_length(double end, double length) => Assert.Equal(length, NowPlaying.Length(TimeSpan.FromSeconds(end)), 1e-9);

    [Theory]
    [InlineData("A$AP Rocky \u2014 Highest 2 Lowest (Original Soundtrack)", "A$AP Rocky", "Highest 2 Lowest (Original Soundtrack)")]
    [InlineData("Polyphia", "Polyphia", "")]
    [InlineData("AC\u2014DC", "AC\u2014DC", "")]
    [InlineData("One \u2014 Two \u2014 Live", "One", "Two \u2014 Live")]
    [InlineData("\u5468\u6770\u502b \u2014 \u8303\u7279\u897f", "\u5468\u6770\u502b", "\u8303\u7279\u897f")]
    [InlineData(" \u2014 Album", "", "Album")]
    [InlineData("", "", "")]
    public void Splits_the_album_off_the_artist(string both, string artist, string album) => Assert.Equal((artist, album), AppleMusic.Split(both));

    static Color Accent(params (int Hex, int Count)[] colors) => Cover.Accent(BackdropTests.Pixels(colors));
    static double Light(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255;

    [Fact]
    public void Accent_is_the_strongest_color_not_the_most_common_one()
    {
        var c = Accent((0x101010, 700), (0xf0f0f0, 200), (0xe4432f, 100));
        Assert.True(c.R > 200 && c.G < 120 && c.B < 120, $"{c}");
    }

    [Fact]
    public void One_odd_pixel_doesnt_decide()
    {
        var c = Accent((0x2060c0, 999), (0xff0000, 1));
        Assert.True(c.B > c.R, $"{c}");
    }

    [Fact]
    public void Dark_covers_get_an_accent_bright_enough_for_black()
    {
        var c = Accent((0x0a0f3c, 900), (0x000000, 100));
        Assert.True(Light(c) >= 0.28 && c.B > c.R, $"{c} {Light(c)}");
    }

    [Theory, InlineData(0x000000), InlineData(0x808080), InlineData(0xffffff), InlineData(0x1c1b1c)]
    public void Covers_without_color_get_light_gray(int hex)
    {
        var c = Accent((hex, 400));
        Assert.True(Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)) < 20 && Light(c) > 0.7, $"{c}");
    }

    [Fact]
    public void Nothing_to_look_at() => Assert.True(Light(Cover.Accent([])) > 0.7);

    [Fact]
    public void A_cover_that_cant_be_read_is_no_cover()
    {
        Assert.Null(Cover.Read(new MemoryStream([1, 2, 3])));
        Assert.Null(Cover.Read(new MemoryStream()));
        Assert.Null(Cover.Read(new MemoryStream([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0, 0, 0, 13]))); // stops after the start of a PNG
        Assert.Null(Cover.Read(new MemoryStream([0xff, 0xd8, 0xff, 0xe0, 0, 16]))); // and of a JPEG
    }

    [Theory]
    [InlineData(0.5, 1, 0.52)]
    [InlineData(0.5, -1, 0.48)]
    [InlineData(0.5, 3, 0.56)]
    [InlineData(0.99, 1, 1)]
    [InlineData(0.01, -1, 0)]
    [InlineData(0, -5, 0)]
    [InlineData(1, 5, 1)]
    [InlineData(0.41999998688697815, 1, 0.44)] // the mixer gives back floats
    [InlineData(0.5, 0.5, 0.51)] // touchpads send parts of a notch
    [InlineData(0.5, 1.5, 0.53)]
    public void Wheel_changes_the_volume_two_percent_a_notch(double volume, double notches, double expected)
        => Assert.Equal(expected, MixerVolume.Step(volume, notches), 6);

    [Fact]
    public void The_volume_shown_is_the_playing_sessions()
    {
        Assert.Null(MixerVolume.Shown([]));
        Assert.Equal(0.3, MixerVolume.Shown([(false, 0.3)])); // paused: no session is playing
        Assert.Equal(0.22, MixerVolume.Shown([(false, 1.0), (true, 0.22)])); // an old session on speakers, playing on headphones
        Assert.Equal(0.5, MixerVolume.Shown([(true, 0.5), (true, 0.9)]));
    }
}
