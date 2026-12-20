using System.Windows;

namespace SmartSidebar;

static class Program
{
    // Test options: --settings <file>   --open <window handle a click on an icon goes to>   --frames <csv of frame times>
    [STAThread]
    static void Main(string[] args)
    {
        string? Option(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        var settings = Settings.Load(Option("--settings") ?? Settings.DefaultPath, out _); // the settings panel will say if the file was damaged
        var target = Option("--open") is { } handle ? (nint)long.Parse(handle) : 0;
        new Application().Run(new SidebarWindow(settings, target, Option("--frames")));
    }
}
