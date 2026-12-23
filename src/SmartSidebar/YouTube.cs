using System.Text.RegularExpressions;

namespace SmartSidebar;

/// <summary>Where YouTube does things its own way: it gives Windows the title and cover of the video the mouse is on, and leaves them there after. The length and the window's title stay those of the one that plays.</summary>
static partial class YouTube
{
    /// <summary>The title of what really plays. When the title changes and the length doesn't, the mouse is on another video.</summary>
    /// <param name="shown">What was shown until now.</param>
    /// <param name="sure">Whether a window has shown its title before. If not it may be a video the mouse was on, before the sidebar started.</param>
    public static string Playing(string title, double length, Track? shown, bool sure, bool browser, IReadOnlyList<string> windows)
    {
        if (shown == null || title == shown.Title || !SameLength(shown.Length, length) || Shows(title, windows)) return title;
        if (Shows(shown.Title, windows)) return shown.Title;
        if (length == 0) return title; // radio stations and livestreams all have the same
        if (sure) return shown.Title;
        return browser && Pages(windows).FirstOrDefault() is { } front ? front : title;
    }

    /// <summary>A video's length is rounded until it has loaded.</summary>
    public static bool SameLength(double a, double b) => Math.Abs(a - b) <= 1;

    /// <summary>Whether some window has this video's page open.</summary>
    public static bool Shows(string title, IReadOnlyList<string> windows) => Pages(windows).Contains(OneSpace(title));

    static IEnumerable<string> Pages(IReadOnlyList<string> windows) => windows.Select(w => Page().Match(OneSpace(w))).Where(m => m.Success).Select(m => m.Groups[1].Value).Distinct();

    // Windows have no double spaces in their titles, videos can.
    static string OneSpace(string title) => string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    // Like "(3) Title - YouTube - Google Chrome", with the number of notifications. Edge says "YouTube and 2 more pages".
    [GeneratedRegex(@"^(?:\([0-9]+\+?\) )?(.+) - YouTube(?: - | \u2014 | and |$)")] private static partial Regex Page();
}
