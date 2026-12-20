using System.Diagnostics;
using System.Windows;

namespace SmartSidebar;

static class Program
{
    // Test options: --settings <file>   --frames <csv of frame times>
    [STAThread]
    static void Main(string[] args)
    {
        string? Option(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }
        double Seconds() => Stopwatch.GetElapsedTime(0).TotalSeconds;

        var settings = Settings.Load(Option("--settings") ?? Settings.DefaultPath, out _);
        new Application().Run(new SidebarWindow(settings, new(Seconds), new(Seconds), Option("--frames")));
    }
}
