using System.Windows.Media;

namespace SmartSidebar;

/// <param name="Length">In seconds. 0 = unknown, like a radio station.</param>
sealed record Track(string Title, string Artist, double Length, ImageSource? Cover, Color Accent);

/// <summary>What is playing and where it is. The source only reports a position now and then, in between it runs on by itself.</summary>
sealed class Player(Func<double> clock)
{
    const double Rounding = 1.5, SeekTakes = 2; // seconds
    double position, at, sought = double.MinValue;
    bool playing;

    public Track? Track;

    public bool Playing
    {
        get => playing;
        set { double now = Position; playing = value; Position = now; }
    }

    public double Position
    {
        get
        {
            double now = position + (playing ? clock() - at : 0);
            return Math.Max(0, Track?.Length > 0 ? Math.Min(now, Track.Length) : now);
        }
        set => (position, at) = (value, clock());
    }

    /// <summary>Jumps there right away, before the player itself has.</summary>
    public void SeekTo(double to) { Position = to; sought = clock(); }

    /// <summary>Where the player says it is. Apple Music only tells whole seconds, so small differences don't count.</summary>
    /// <param name="age">How many seconds ago that was.</param>
    public void Report(double reported, double age)
    {
        if (clock() - sought < SeekTakes || clock() - age < sought) return; // still about the place before the jump
        double there = reported + (playing ? age : 0);
        if (Math.Abs(there - Position) > Rounding) Position = there;
    }

    public void Change(Track? to, double reported, double age)
    {
        bool same = to?.Title == Track?.Title && to?.Artist == Track?.Artist && to?.Length == Track?.Length;
        Track = to;
        if (same) return;
        sought = double.MinValue;
        Position = reported + (playing ? age : 0);
    }
}
