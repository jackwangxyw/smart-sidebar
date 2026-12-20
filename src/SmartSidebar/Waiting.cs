namespace SmartSidebar;

/// <summary>The Claude sessions that finished or want something, until the user has noticed.</summary>
/// <param name="clock">In seconds.</param>
sealed class Waiting(Func<nint, bool> windowExists, Func<int, bool> processRuns, Func<double> clock)
{
    const double Chance = 3; // seconds it stays at least when its window is already in front, to be seen at all
    readonly List<(nint Window, int Process)> sessions = [];
    double since;
    uint lastInput;
    (int, int) lastMouse;

    public bool Any => sessions.Count > 0;
    /// <summary>0 = none, or its window couldn't be found.</summary>
    public nint Newest => Any ? sessions[^1].Window : 0;
    public bool In(nint window) => window != 0 && sessions.Any(s => s.Window == window);

    public void Add(nint window, int process)
    {
        if (window == 0 && !processRuns(process)) process = 0; // ended right after sending it, which says nothing
        sessions.RemoveAll(s => s == (window, process));
        sessions.Add((window, process));
        since = clock();
    }

    public void Clear() => sessions.Clear();

    /// <summary>Drops the ones whose window was closed, or whose program ended if the window isn't known.</summary>
    /// <returns>That was the last one.</returns>
    public bool Forget() => sessions.RemoveAll(s => s.Window != 0 ? !windowExists(s.Window) : s.Process != 0 && !processRuns(s.Process)) > 0 && !Any;

    /// <summary>Call it a few times a second. Input without the mouse moving can only be the keyboard, the wheel or a button.</summary>
    /// <param name="input">When Windows last got any input.</param>
    /// <param name="button">A mouse button went down since the last call.</param>
    /// <returns>The user did something in a window where Claude is waiting.</returns>
    public bool Noticed(nint front, uint input, (int X, int Y) mouse, bool button)
    {
        bool acted = button || input != lastInput && mouse == lastMouse;
        (lastInput, lastMouse) = (input, mouse);
        return acted && In(front) && clock() - since >= Chance;
    }
}
