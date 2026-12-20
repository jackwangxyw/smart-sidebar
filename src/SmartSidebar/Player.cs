using System.Windows.Media;

namespace SmartSidebar;

/// <param name="Length">In seconds. 0 = unknown, like a radio station.</param>
sealed record Track(string Title, string Artist, double Length, ImageSource? Cover, Color Accent);

/// <summary>What is playing and where it is. The source only reports a position now and then, in between it runs on by itself.</summary>
sealed class Player(Func<double> clock)
{
    double position, at;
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
}
