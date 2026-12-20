namespace SmartSidebar;

public readonly record struct Area(int Left, int Top, int Right, int Bottom)
{
    public bool Covers(Area a) => Left <= a.Left && Top <= a.Top && Right >= a.Right && Bottom >= a.Bottom;
    public bool Touches(Area a) => Left < a.Right && Right > a.Left && Top < a.Bottom && Bottom > a.Top;
}

/// <summary>Bounds in physical pixels. Scale is 1 at 96 dpi. Id stays the same across restarts and replugging.</summary>
public sealed record Screen(string Id, bool Primary, int Left, int Top, int Right, int Bottom, double Scale)
{
    public Area Area => new(Left, Top, Right, Bottom);
}

/// <summary>A visible window, in front-to-back order. Overlay: clicks go through it or it can't be activated,
/// like recording overlays and the window Windows shows while switching desktops.</summary>
public readonly record struct Beneath(nint Window, Area Area, bool Maximized, bool Overlay, bool Desktop);

public static class Screens
{
    /// <summary>The chosen monitor, or the primary one while it's gone or nothing was chosen. Null if Windows has none right now.</summary>
    public static Screen? Pick(IReadOnlyList<Screen> screens, string? id) =>
        screens.FirstOrDefault(s => s.Id == id) ?? screens.FirstOrDefault(s => s.Primary);

    /// <summary>
    /// The fullscreen app right under the bar, or 0. A maximized window with the taskbar hidden
    /// covers the whole monitor too, so size alone doesn't decide it.
    /// </summary>
    public static nint FullscreenUnder(Area bar, Screen screen, IEnumerable<Beneath> windows)
    {
        foreach (var w in windows)
        {
            if (w.Overlay || !w.Area.Touches(bar)) continue;
            return !w.Desktop && !w.Maximized && w.Area.Covers(screen.Area) ? w.Window : 0;
        }
        return 0;
    }
}
