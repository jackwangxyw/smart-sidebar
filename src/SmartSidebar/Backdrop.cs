namespace SmartSidebar;

/// <summary>What's on the screen beside the sidebar. On something almost as black as itself it gets a light line around it, or nobody would see it.</summary>
static class Backdrop
{
    // Dark apps are 0.006 to 0.033 (GitHub, VS Code, Windows, Discord), 0 is black and 1 is white. Two limits, so a color in between can't make it flicker.
    const double Dark = 0.04, Bright = 0.06;

    /// <param name="on">Whether the line is there now.</param>
    public static bool Line(double light, bool on) => light < (on ? Bright : Dark);

    /// <summary>How light these pixels are to the eye, on average.</summary>
    /// <param name="pixels">Blue, green, red and a spare byte each.</param>
    public static double Light(byte[] pixels)
    {
        double sum = 0;
        for (int i = 0; i + 3 < pixels.Length; i += 4) sum += 0.0722 * Linear[pixels[i]] + 0.7152 * Linear[pixels[i + 1]] + 0.2126 * Linear[pixels[i + 2]];
        return sum / Math.Max(1, pixels.Length / 4);
    }

    static readonly double[] Linear = [.. Enumerable.Range(0, 256).Select(v => v / 255.0).Select(c => c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4))];

    /// <summary>The strip of screen beside the widest part of the sidebar, where nothing of its own is.</summary>
    public static Area Beside(List<Span> body, Screen screen, Side side)
    {
        const double gap = 4, wide = 12;
        var widest = body.MaxBy(s => s.W);
        int X(double u) => side == Side.Right ? screen.Right - (int)Math.Ceiling(u * screen.Scale) : screen.Left + (int)Math.Ceiling(u * screen.Scale);
        int Y(double v) => screen.Top + (int)Math.Round(v * screen.Scale);
        int near = X(widest.W + gap), far = X(widest.W + gap + wide);
        return new(Math.Min(near, far), Y(widest.A), Math.Max(near, far), Y(widest.B));
    }
}
