using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;

namespace SmartSidebar;

/// <summary>Where Apple Music does things its own way.</summary>
static class AppleMusic
{
    public static bool Is(string player) => player.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase);

    /// <summary>Apple Music puts both in the artist, with a long dash in between.</summary>
    public static (string Artist, string Album) Split(string both)
    {
        int dash = both.IndexOf(" \u2014 ", StringComparison.Ordinal);
        return dash < 0 ? (both, "") : (both[..dash], both[(dash + 3)..]);
    }

    /// <summary>It ignores Windows' seek command, so this moves the progress slider in its window. That also works while it's minimized.</summary>
    /// <returns>False when there was no slider to move.</returns>
    public static bool MoveSlider(double to)
    {
        foreach (var process in Process.GetProcessesByName("AppleMusic"))
            using (process)
            {
                if (process.MainWindowHandle == 0) continue;
                try
                {
                    var slider = AutomationElement.FromHandle(process.MainWindowHandle).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "LCDScrubber"));
                    if (slider == null) continue;
                    var range = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
                    range.SetValue(Math.Clamp(to, range.Current.Minimum, range.Current.Maximum));
                    return true;
                }
                catch (Exception e) when (e is ElementNotAvailableException or ElementNotEnabledException or COMException) { } // Apple Music is closing, or between two tracks
            }
        return false;
    }
}
