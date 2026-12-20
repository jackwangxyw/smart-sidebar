namespace SmartSidebar;

/// <summary>The Claude sessions that finished or want something, until the user has noticed.</summary>
/// <param name="clock">In seconds.</param>
sealed class Waiting(Func<nint, bool> windowExists, Func<int, bool> processRuns, Func<double> clock)
{
    const double Chance = 3; // seconds it stays at least when its window is already in front, to be seen at all
    readonly List<(nint Window, ClaudeEvent Event)> sessions = [];
    double since;
    uint lastInput;
    (int, int) lastMouse;

    public bool Any => sessions.Count > 0;
    /// <summary>Window 0 = it couldn't be found.</summary>
    public (nint Window, ClaudeEvent Event)? Newest => Any ? sessions[^1] : null;
    public bool In(nint window) => window != 0 && sessions.Any(s => s.Window == window);

    public void Add(nint window, ClaudeEvent e)
    {
        if (window == 0 && !processRuns(e.Process)) e = e with { Process = 0 }; // ended right after sending it, which says nothing
        sessions.RemoveAll(s => s.Window == window && s.Event.Process == e.Process);
        sessions.Add((window, e));
        since = clock();
    }

    public void Clear() => sessions.Clear();

    /// <summary>Drops the ones whose window was closed, or whose program ended if the window isn't known.</summary>
    /// <returns>There were some.</returns>
    public bool Forget() => sessions.RemoveAll(s => s.Window != 0 ? !windowExists(s.Window) : s.Event.Process != 0 && !processRuns(s.Event.Process)) > 0;

    /// <summary>Call it a few times a second. Keys go to the window in front. Input that's neither a key nor a move can only be the wheel, and that goes to the window under the mouse.</summary>
    /// <param name="input">When Windows last got any input.</param>
    /// <param name="pressed">A key or mouse button went down since the last call.</param>
    /// <returns>The user did something in a window where Claude is waiting.</returns>
    public bool Noticed(nint front, nint under, uint input, (int X, int Y) mouse, bool pressed)
    {
        bool scrolled = input != lastInput && mouse == lastMouse && under == front;
        (lastInput, lastMouse) = (input, mouse);
        return (pressed || scrolled) && In(front) && clock() - since >= Chance;
    }
}
