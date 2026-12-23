using System.Text.RegularExpressions;

namespace SmartSidebar;

/// <summary>Where YouTube does things its own way: it gives Windows the title and cover of the video the mouse is on, and leaves them there after. The length stays that of the one that plays.</summary>
static partial class YouTube
{
    /// <summary>Whether a new title is only that of a video the mouse is on.</summary>
    /// <param name="preview">The title that was ignored before this one. It stays ignored when the browser goes to another tab.</param>
    public static bool IsPreview(Track shown, string title, double length, string? preview, IReadOnlyList<string> windows) =>
        title != shown.Title && SameLength(shown.Length, length) && !Shows(title, windows) && (title == preview || Shows(shown.Title, windows));

    /// <summary>A video's length is rounded until it has loaded.</summary>
    public static bool SameLength(double a, double b) => Math.Abs(a - b) <= 1;

    /// <summary>Whether some window has this video's page open.</summary>
    public static bool Shows(string title, IReadOnlyList<string> windows)
    {
        string page = OneSpace(title) + " - YouTube";
        return windows.Select(w => Notifications().Replace(OneSpace(w), "")).Any(w => w.StartsWith(page, StringComparison.Ordinal) && !w.StartsWith(page + " Music", StringComparison.Ordinal));
    }

    // Windows have no double spaces in their titles, videos can.
    static string OneSpace(string title) => string.Join(' ', title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    [GeneratedRegex(@"^\([0-9]+\+?\) ")] private static partial Regex Notifications();
}
