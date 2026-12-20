using System.IO;

namespace SmartSidebar;

static class Program
{
    // Test options: --settings <file>   --frames <csv of frame times>
    [STAThread]
    static void Main(string[] args)
    {
        string? Option(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        using var only = new Mutex(true, "SmartSidebar is running", out bool first);
        if (!first) return;
        // It has no window that could show an error, so a crash leaves a note.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SmartSidebar", "crash.txt"), $"{DateTime.Now}\n{e.ExceptionObject}");
        new App(Option("--settings") ?? Settings.DefaultPath, Option("--frames")).Run();
    }
}
