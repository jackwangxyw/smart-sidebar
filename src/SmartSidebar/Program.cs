using System.Windows;

namespace SmartSidebar;

static class Program
{
    // Test options: --monitor \\.\DISPLAY1   --open <window handle a click on an icon goes to>   --frames <csv of frame times>
    [STAThread]
    static void Main(string[] args)
    {
        string? Option(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        var screen = Native.FindScreen(Option("--monitor"));
        var target = Option("--open") is { } handle ? (nint)long.Parse(handle) : 0;
        new Application().Run(new SidebarWindow(screen, target, Option("--frames")));
    }
}
