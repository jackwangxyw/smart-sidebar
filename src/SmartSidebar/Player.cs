using System.Windows.Media;

namespace SmartSidebar;

/// <param name="Length">In seconds. 0 = unknown, like a radio station.</param>
sealed record Track(string Title, string Artist, double Length, ImageSource? Cover, Color Accent);

/// <summary>What is playing and where it is. The source only reports a position now and then, in between it runs on by itself.</summary>
sealed class Player(Func<double> clock)
{
    const double Rounding = 1.5, SeekTakes = 2; // seconds
    double position, at, before, sought = double.MinValue, changed = double.MinValue, rate = 1;
    bool playing;

    public Track? Track;
    /// <summary>What the player says it can do. A video on a website has no next one, a livestream can't seek.</summary>
    public (bool Seek, bool Previous, bool Next) Can = (true, true, true);

    public bool Playing
    {
        get => playing;
        set { if (value == playing) return; double now = Position; playing = value; Position = now; changed = clock(); }
    }

    public bool Seekable => Can.Seek && Track?.Length > 0;

    double Moved(double seconds) => playing ? seconds * rate : 0;

    /// <summary>1.5 for a video at 1.5x.</summary>
    public double Rate
    {
        get => rate;
        set { if (value == rate) return; double now = Position; rate = value; Position = now; changed = clock(); }
    }

    public double Position
    {
        get
        {
            double now = position + Moved(clock() - at);
            return Math.Max(0, Track?.Length > 0 ? Math.Min(now, Track.Length) : now);
        }
        set => (position, at) = (value, clock());
    }

    /// <summary>Jumps there right away, before the player itself has.</summary>
    public void SeekTo(double to)
    {
        before = Position;
        Position = Track?.Length > 0 ? Math.Clamp(to, 0, Math.Max(0, Track.Length - 1)) : to;
        sought = clock();
    }

    /// <summary>The player didn't do that jump: back to where it was, plus what it played since.</summary>
    public void Refused()
    {
        if (sought == double.MinValue) return; // another song came in the meantime
        Position = before + Moved(clock() - sought);
        sought = double.MinValue;
    }

    /// <summary>Where the player says it is. Apple Music only tells whole seconds, so small differences don't count.</summary>
    /// <param name="age">How many seconds ago that was.</param>
    public void Report(double reported, double age)
    {
        if (clock() - sought < SeekTakes || clock() - age < sought) return; // still about the place before the jump
        if (clock() - age < changed) return; // from before it was paused or changed its speed
        double there = reported + Moved(age);
        if (Math.Abs(there - Position) > Rounding) Position = there;
    }

    public void Change(Track? to, double reported, double age)
    {
        bool same = to?.Title == Track?.Title && to?.Artist == Track?.Artist && to?.Length == Track?.Length;
        Track = to;
        if (same) return;
        sought = double.MinValue;
        Position = reported + Moved(age);
    }
}
