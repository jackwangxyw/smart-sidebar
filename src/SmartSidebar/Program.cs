using System.IO;

namespace SmartSidebar;

static class Program
{
    // --quit                     closes the sidebar that's running and waits until it's gone. For the installer.
    // Test options: --settings <file>   --frames <csv of frame times>
    [STAThread]
    static void Main(string[] args)
    {
        string? Option(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        using var only = new Mutex(false, "SmartSidebar is running");
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "SmartSidebar quit");
        bool quitting = args.Contains("--quit"), alone = Take(only, 0);
        if (quitting && !alone) { quit.Set(); alone = Take(only, 10_000); }
        if (quitting) { Environment.ExitCode = alone ? 0 : 1; return; }
        if (!alone) return;

        // It has no window that could show an error, so a crash leaves a note.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            File.WriteAllText(Path.Combine(App.Data, "crash.txt"), $"{DateTime.Now}\n{e.ExceptionObject}");
        Directory.CreateDirectory(App.Data);
        var app = new App(Option("--settings") ?? Settings.DefaultPath, Option("--frames"));
        ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => app.Dispatcher.BeginInvoke(() => app.Shutdown()), null, Timeout.Infinite, executeOnlyOnce: true);
        app.Run();
    }

    static bool Take(Mutex mutex, int milliseconds)
    {
        try { return mutex.WaitOne(milliseconds); }
        catch (AbandonedMutexException) { return true; } // the other one crashed
    }
}
