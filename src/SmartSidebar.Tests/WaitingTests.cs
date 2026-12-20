namespace SmartSidebar.Tests;

public class WaitingTests
{
    readonly HashSet<nint> windows = [10, 20];
    readonly HashSet<int> processes = [1, 2];
    double now;
    uint input = 5;
    (int, int) mouse = (100, 100);
    readonly Waiting w;
    public WaitingTests() => w = new(windows.Contains, processes.Contains, () => now);

    bool Noticed(nint front, bool button = false) => w.Noticed(front, input, mouse, button);

    [Fact]
    public void Remembers_the_newest_until_cleared()
    {
        Assert.Equal((false, 0), (w.Any, w.Newest));
        w.Add(10, 1); w.Add(20, 2);
        Assert.Equal((true, 20, true, true, false), (w.Any, w.Newest, w.In(10), w.In(20), w.In(0)));
        w.Clear();
        Assert.Equal((false, 0, false), (w.Any, w.Newest, w.In(10)));
        w.Add(0, 1);
        Assert.Equal((true, 0, false), (w.Any, w.Newest, w.In(0))); // a window that couldn't be found isn't any window
    }

    [Fact]
    public void Typing_scrolling_or_clicking_there_counts()
    {
        w.Add(10, 1); Noticed(10);
        now = 4; Assert.False(Noticed(10));
        input++; Assert.True(Noticed(10));
        Assert.False(Noticed(10));
        mouse = (200, 100); input++; Assert.True(Noticed(10, button: true)); // also while the mouse moves
    }

    [Fact]
    public void Moving_the_mouse_or_using_another_window_doesnt()
    {
        w.Add(10, 1); Noticed(10);
        now = 4; input++; mouse = (101, 100); Assert.False(Noticed(10));
        input++; Assert.False(Noticed(30));
        Assert.False(Noticed(30, button: true));
        Assert.False(Noticed(10));
    }

    [Fact]
    public void What_happens_right_when_it_comes_up_doesnt()
    {
        w.Add(10, 1);
        now = 1; input++; Assert.False(Noticed(10)); // still typing, hasn't had a chance to see it
        now = 2.9; input++; Assert.False(Noticed(10));
        now = 3.1; Assert.False(Noticed(10)); // that was before
        input++; Assert.True(Noticed(10));
    }

    [Fact]
    public void Forgets_sessions_that_are_gone()
    {
        w.Add(10, 1); w.Add(20, 2);
        Assert.False(w.Forget());
        processes.Clear(); Assert.False(w.Forget()); // the window is still there to go to
        windows.Remove(20); Assert.False(w.Forget());
        Assert.Equal(10, w.Newest);
        windows.Remove(10); Assert.True(w.Forget());
        Assert.False(w.Any);

        processes.Add(3); w.Add(0, 3); // no window known, so the program counts
        Assert.False(w.Forget());
        processes.Remove(3); Assert.True(w.Forget());
        w.Add(0, 0); Assert.False(w.Forget()); // nothing to go by
        w.Clear(); w.Add(0, 99); Assert.False(w.Forget()); // it had already ended when its message came
    }
}
