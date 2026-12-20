namespace SmartSidebar;

/// <summary>The timer. All times are in seconds.</summary>
/// <param name="clock">Seconds that also count while the PC sleeps.</param>
public sealed class Countdown(Func<double> clock)
{
    double left = 12 * 60;
    double? end; // when it runs out, while it's running
    double scrolled; // part of a minute, a touchpad sends many small steps

    public double Set { get; private set; } = 12 * 60;
    public double Left => end is { } at ? Math.Max(0, at - clock()) : left;
    public bool Running => end != null;
    public bool Active => Running || left < Set;

    public void Toggle()
    {
        if (Running) { left = Left; end = null; }
        else end = clock() + left;
    }

    public void Reset() { end = null; left = Set; }

    /// <summary>True once, when the time is up.</summary>
    public bool Finish()
    {
        if (!Running || Left > 0) return false;
        Reset();
        return true;
    }

    public void Choose(double seconds) { Set = Math.Clamp(Math.Round(seconds / 60), 1, 120) * 60; Reset(); }

    public void Plus() => Choose((Math.Floor(Set / 300) + 1) * 300);
    public void Minus() => Choose((Math.Ceiling(Set / 300) - 1) * 300);

    public void Scroll(double minutes)
    {
        if (Active) return;
        scrolled = scrolled * minutes < 0 ? minutes : scrolled + minutes;
        double whole = Math.Truncate(scrolled);
        scrolled -= whole;
        if (whole != 0) Choose(Set + whole * 60);
    }
}
