using System.IO;
using System.Runtime.CompilerServices;

namespace SmartSidebar;

static class Program
{
    // --quit                     closes the sidebar that's running and waits until it's gone. For the installer.
    // --hook, --statusline       Claude Code starts these, see ClaudeCode.cs
    // --connect, --disconnect    puts them into Claude Code's settings or takes them out, like the switch in the settings. The uninstaller does the second.
    // Test options: --settings <file>   --frames <csv of frame times>
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--hook"]) { ClaudeCode.Hook(); return 0; }
        if (args is ["--statusline"]) return ClaudeCode.StatusLine();
        if (args is ["--connect"] or ["--disconnect"]) return ClaudeCode.Turn(args[0] == "--connect") == null ? 0 : 1;
        return Sidebar(args);
    }

    [MethodImpl(MethodImplOptions.NoInlining)] // so the ones above don't load WPF
    static int Sidebar(string[] args)
    {
        string? Option(string name) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : null; }

        using var only = new Mutex(false, "SmartSidebar is running");
        using var quit = new EventWaitHandle(false, EventResetMode.AutoReset, "SmartSidebar quit");
        bool quitting = args.Contains("--quit"), alone = Take(only, 0);
        if (quitting && !alone) { quit.Set(); alone = Take(only, 10_000); }
        if (quitting) return alone ? 0 : 1;
        if (!alone) return 0;

        // It has no window that could show an error, so a crash leaves a note.
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            File.WriteAllText(Path.Combine(Settings.Data, "crash.txt"), $"{DateTime.Now}\n{e.ExceptionObject}");
        Directory.CreateDirectory(Settings.Data);
        var app = new App(Option("--settings") ?? Settings.DefaultPath, Option("--frames"));
        ThreadPool.RegisterWaitForSingleObject(quit, (_, _) => app.Dispatcher.BeginInvoke(() => app.Shutdown()), null, Timeout.Infinite, executeOnlyOnce: true);
        return app.Run();
    }

    static bool Take(Mutex mutex, int milliseconds)
    {
        try { return mutex.WaitOne(milliseconds); }
        catch (AbandonedMutexException) { return true; } // the other one crashed
    }
}
