namespace SmartSidebar.Tests;

public class ScreensTests
{
    static readonly Screen A = new("idA", true, 0, 0, 2560, 1440, 1), B = new("idB", false, -2560, 0, 0, 1440, 1);

    [Fact] public void No_choice_means_primary() => Assert.Equal(A, Screens.Pick([B, A], null));
    [Fact] public void Chosen_one_wins() => Assert.Equal(B, Screens.Pick([A, B], "idB"));
    [Fact] public void Chosen_one_gone_means_primary() => Assert.Equal(A, Screens.Pick([A], "idB"));
    [Fact] public void No_monitors_at_all_means_none() => Assert.Null(Screens.Pick([], "idB"));

    // ---- fullscreen ----
    static readonly Area Bar = new(2554, 655, 2560, 785);
    static Beneath App(int l, int t, int r, int b, bool maximized = false, bool overlay = false, bool desktop = false, nint window = 1) => new(window, new(l, t, r, b), maximized, overlay, desktop);

    static bool Fullscreen(params Beneath[] windows) => Screens.FullscreenUnder(Bar, A, windows) != 0;

    [Fact] public void Nothing_there() => Assert.False(Fullscreen());
    [Fact] public void Fullscreen_window() => Assert.True(Fullscreen(App(0, 0, 2560, 1440)));
    [Fact] public void Bigger_than_the_monitor_still_counts() => Assert.True(Fullscreen(App(-8, -8, 2568, 1448)));
    [Fact] public void Maximized_window_does_not() => Assert.False(Fullscreen(App(-8, -8, 2568, 1400, maximized: true)));
    [Fact] public void Maximized_over_a_hidden_taskbar_does_not() => Assert.False(Fullscreen(App(-8, -8, 2568, 1448, maximized: true)));
    [Fact] public void The_desktop_itself_does_not() => Assert.False(Fullscreen(App(-2560, 0, 2560, 1440, desktop: true)));
    [Fact] public void Fullscreen_on_the_other_monitor_does_not() => Assert.False(Fullscreen(App(-2560, 0, 0, 1440), App(-2560, 0, 2560, 1440, desktop: true)));
    [Fact] public void Window_in_front_of_the_fullscreen_one_brings_the_bar_back() => Assert.False(Fullscreen(App(1500, 200, 2560, 1200), App(0, 0, 2560, 1440)));
    [Fact] public void Window_elsewhere_in_front_does_not() => Assert.True(Fullscreen(App(100, 100, 900, 900), App(0, 0, 2560, 1440)));
    [Fact] public void Overlays_are_ignored() => Assert.False(Fullscreen(App(0, 0, 2560, 1440, overlay: true), App(0, 0, 2560, 1400)));
    [Fact] public void Says_which_window_it_is() => Assert.Equal(7, Screens.FullscreenUnder(Bar, A,
        [App(0, 0, 2560, 1440, overlay: true, window: 5), App(100, 100, 900, 900, window: 6), App(0, 0, 2560, 1440, window: 7), App(0, 0, 2560, 1440, window: 8)]));
}
