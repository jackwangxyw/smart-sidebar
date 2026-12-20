using System.IO;
using System.Text.RegularExpressions;

namespace SmartSidebar;

/// <summary>Finds the window a Claude Code session is in, and whether Claude is open anywhere.</summary>
static partial class ClaudeWindow
{
    static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase) { "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "vivaldi.exe", "arc.exe", "zen.exe" };

    /// <summary>The window the session runs in: that of the nearest parent program that has one, like VS Code or a terminal. 0 if it can't be told.</summary>
    public static nint Of(int process, string folder)
    {
        var processes = Native.Processes();
        var windows = Native.TitledWindows();
        for (int i = 0; i < 32 && processes.TryGetValue(process, out var p); i++)
        {
            // A shell started from the Start menu belongs to Explorer, and shows up in Windows Terminal without being its child.
            bool loose = p.Name.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase);
            var mine = windows.Where(w => loose ? processes.TryGetValue(w.Process, out var owner) && owner.Name.Equals("WindowsTerminal.exe", StringComparison.OrdinalIgnoreCase) : w.Process == process)
                .Select(w => (w.Window, w.Title)).ToList();
            if (mine.Count > 0 || loose) return Pick(mine, folder);
            process = p.Parent;
        }
        return 0;
    }

    /// <summary>Claude and Codex, each counted in the terminal and VS Code as soon as they run. Claude's desktop app and web page count while a window shows them.</summary>
    public static (bool Claude, bool Codex) Running()
    {
        var processes = Native.Processes();
        var windows = Native.TitledWindows();
        bool Named(int id, string name) => processes.TryGetValue(id, out var p) && p.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
        bool claude = processes.Any(p => p.Value.Name.Equals("claude.exe", StringComparison.OrdinalIgnoreCase) && !IsDesktopApp(p.Key))
            || windows.Any(w => Named(w.Process, "claude.exe") || IsClaudeTab(w.Title) && processes.TryGetValue(w.Process, out var p) && Browsers.Contains(p.Name));
        return (claude, processes.Values.Any(p => p.Name.Equals("codex.exe", StringComparison.OrdinalIgnoreCase)));
    }

    // The desktop app has the same name as Claude Code, and stays in the tray with its window closed.
    static bool IsDesktopApp(int process) => Native.PathOf(process) is not { } path
        || path.Contains(@"\WindowsApps\", StringComparison.OrdinalIgnoreCase) || path.Contains(@"\AnthropicClaude\", StringComparison.OrdinalIgnoreCase);

    // what VS Code puts behind the folder's name, like "(Workspace)" or "[SSH: host]"
    [GeneratedRegex(@" (\(Workspace\)|\[[^\]]+\])$")] private static partial Regex VSCodeExtra();
    [GeneratedRegex(" and [0-9]+ more pages?$")] private static partial Regex EdgeOtherTabs();

    /// <summary>One program can have many windows, like VS Code. The right one has the session's folder in its title, between dashes.</summary>
    /// <param name="windows">From front to back.</param>
    /// <returns>0 if there is none. The frontmost if no title fits.</returns>
    public static nint Pick(IReadOnlyList<(nint Window, string Title)> windows, string folder)
    {
        for (string? f = Path.TrimEndingDirectorySeparator(folder); !string.IsNullOrEmpty(f); f = Path.GetDirectoryName(f))
            foreach (var (window, title) in windows)
                if (Path.GetFileName(f) is { Length: > 0 } name && title.Split(" - ").Any(part => part.Equals(name, StringComparison.OrdinalIgnoreCase) || VSCodeExtra().Replace(part, "").Equals(name, StringComparison.OrdinalIgnoreCase))) return window;
        return windows.Count > 0 ? windows[0].Window : 0;
    }

    /// <summary>Browsers put the open tab's title in theirs, and Claude's pages end with its name.</summary>
    public static bool IsClaudeTab(string title)
    {
        var parts = title.Split([" - ", " \u2014 "], StringSplitOptions.None);
        if (parts[^1].Replace("\u200b", "") == "Microsoft Edge") return parts.SkipLast(1).TakeLast(2).Any(p => EdgeOtherTabs().Replace(p, "") == "Claude"); // it can have the profile's name in between
        return parts[^1] == "Claude" || parts.Length > 1 && parts[^2] == "Claude";
    }
}
