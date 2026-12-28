using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace SmartSidebar;

/// <summary>Connects the sidebar to the real music, limits, load and files.</summary>
sealed class App : Application
{
    static readonly string CodexSessions = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex", "sessions");

    readonly string settingsPath;
    readonly Player player = new(Seconds);
    readonly Countdown timer = new(Seconds);
    readonly SidebarWindow bar;
    readonly NowPlaying music;
    Load? load;
    readonly Shelf shelf = new();
    readonly DispatcherTimer save = new() { Interval = TimeSpan.FromMilliseconds(500) }, second = new() { Interval = TimeSpan.FromSeconds(1) }, limitReset = new();
    readonly CancellationTokenSource quitting = new();
    FileSystemWatcher? limitsWatcher;
    Limits? claude, codex;
    bool claudeRuns, codexRuns, looking, measuring, unsaved;
    readonly Waiting waiting = new(Native.IsWindow, Native.Runs, Seconds);
    readonly DispatcherTimer attention = new(); // runs while Claude is waiting
    readonly DispatcherTimer askAgain = new() { Interval = Limits.AskAgain(null, default) };
    readonly DispatcherTimer comeback = new() { Interval = TimeSpan.FromSeconds(3) }; // runs while Claude or Codex is pinned but not running

    double asked = double.NegativeInfinity;
    bool asking;

    static double Seconds() => Stopwatch.GetElapsedTime(0).TotalSeconds;

    public App(string settingsPath, string? framesFile)
    {
        this.settingsPath = settingsPath;
        var settings = Settings.Load(settingsPath, out bool damaged);
        bar = new(settings, player, timer, framesFile);
        bar.SettingsChanged += s => { save.Stop(); save.Start(); shelf.Use(s); };
        save.Tick += (_, _) => Save();
        var panel = bar.View.Settings;
        if (damaged) panel.Notice = "Settings file was damaged, using defaults";
        panel.Quit += Shutdown;
        bar.View.GearClicked += () => { panel.Startup = Autostart.On; panel.ClaudeCode = ClaudeCode.On; }; // both can be changed elsewhere too
        panel.StartupChanged += on => { Autostart.On = on; panel.Startup = on; };
        panel.ClaudeCodeChanged += on => { panel.Notice = ClaudeCode.Turn(on) ?? ""; panel.ClaudeCode = ClaudeCode.On; AskUsage(0); };
        panel.AddFolder += AddFolder;

        music = new(player);
        music.Changed += bar.ShowMusic;
        bar.View.Music.PlayPause += music.PlayPause;
        bar.View.Music.Skip += music.Skip;
        bar.View.Music.Seek += music.Seek;
        bar.View.Music.Volume += music.TurnVolume;
        music.VolumeChanged += bar.View.Music.ShowVolume;

        second.Tick += (_, _) => EachSecond();
        bar.Watched += on =>
        {
            second.IsEnabled = on;
            if (!on) return;
            ReadLoad(first: true);
            music.ReadPosition();
            LookForApps();
            shelf.Refresh();
        };

        bar.View.Claude.Open += () => { var to = waiting.Newest?.Window ?? 0; if (to == 0 || Native.GoTo(to)) Seen(); };
        bar.FrontChanged += front => { if (waiting.In(front)) Seen(); };
        attention.Tick += (_, _) => Attend();
        comeback.Tick += (_, _) => LookForApps();
        askAgain.Tick += (_, _) => LookForApps();
        askAgain.Start();
        limitReset.Tick += (_, _) => { limitReset.Stop(); ShowLimits(); };

        shelf.Changed += bar.ShowShelf;
        shelf.Landed += bar.DownloadLanded;
        bar.FilesDropped += paths => bar.Change(bar.Settings with { Shelf = [.. paths.Union(bar.Settings.Shelf ?? [], StringComparer.OrdinalIgnoreCase)] });
        bar.FileTaken += file => bar.Change(bar.Settings with { Shelf = [.. (bar.Settings.Shelf ?? []).Except([file.Path], StringComparer.OrdinalIgnoreCase)] });
        bar.View.Shelf.Clear += () => bar.Change(bar.Settings with { Shelf = null });
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        bar.Show();
        shelf.Use(bar.Settings);
        limitsWatcher = new(Settings.Data, LimitsFile.Name) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
        limitsWatcher.Renamed += (_, _) => Dispatcher.BeginInvoke(ReadLimits);
        limitsWatcher.Changed += (_, _) => Dispatcher.BeginInvoke(ReadLimits);
        limitsWatcher.EnableRaisingEvents = true;
        ReadLimits();
        LookForApps();
        _ = HookPipe.Listen(HookPipe.Name, Hear, quitting.Token);
        _ = music.Start();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        quitting.Cancel();
        if (save.IsEnabled) Save();
        limitsWatcher?.Dispose();
        shelf.Dispose();
        base.OnExit(e);
    }

    // When it doesn't work, the timer keeps going and tries again.
    void Save()
    {
        bool saved = bar.Settings.Save(settingsPath);
        if (saved) save.Stop();
        if (saved == unsaved) bar.View.Settings.Notice = saved ? "" : "Can't save the settings";
        unsaved = !saved;
    }

    // Only while the sidebar is open, or a pinned bubble needs it.
    int seconds;
    void EachSecond()
    {
        ReadLoad();
        music.ReadPosition();
        if (++seconds % 3 == 0) LookForApps();
    }

    // Counting what every program does on the GPU takes too long for the thread that draws.
    async void ReadLoad(bool first = false)
    {
        if (measuring) return;
        measuring = true;
        var now = await Task.Run(() =>
        {
            load ??= new();
            if (!first) return load.Read();
            load.Begin(); // the numbers start counting here
            return ((double Cpu, double Ram, double? Gpu)?)null;
        });
        measuring = false;
        if (now is { } n) bar.ShowLoad(n.Cpu, n.Ram, n.Gpu);
    }

    // ---------- Claude and Codex ----------

    async void LookForApps()
    {
        if (looking) return;
        looking = true;
        (claudeRuns, codexRuns, var newCodex) = await Task.Run(() =>
        {
            var (a, b) = ClaudeWindow.Running();
            return (a, b, b ? ReadCodex() : null);
        });
        codex = newCodex ?? codex;
        looking = false;
        ShowLimits();
        if (claudeRuns) AskUsage(askAgain.Interval.TotalSeconds - 10); // the timer isn't exact
    }

    /// <summary>The desktop app and claude.ai don't report what they use, so ask for it now and then while Claude is open.</summary>
    /// <param name="apart">Not again within this many seconds.</param>
    async void AskUsage(double apart)
    {
        if (asking || Seconds() - asked < apart || !bar.Settings.IsOn(ItemId.Claude)) return;
        asking = true;
        asked = Seconds();
        askAgain.Stop(); askAgain.Start();
        bar.View.Settings.UsageProblem = await Task.Run(async () => ClaudeCode.On ? await ClaudeCode.SaveUsage(quitting.Token) : null) ?? "";
        asking = false;
    }

    void ReadLimits()
    {
        if (ReadEnd(Path.Combine(Settings.Data, LimitsFile.Name)) is not { } text || Limits.FromClaude(text) is not { } now) return; // when it's being swapped, another event comes
        var alert = Limits.Warning(claude, now, DateTimeOffset.Now);
        claude = now;
        ShowLimits();
        if (alert != Alert.None) bar.Raise(alert);
    }

    void ShowLimits()
    {
        var now = DateTimeOffset.Now;
        var usage = claude?.Show(now) ?? new(null, null, "");
        if (!(usage.Now >= Limits.High)) bar.ClearUsageAlert();
        bar.ShowUsage(ItemId.Claude, claudeRuns || waiting.Any ? usage : null);
        bar.ShowUsage(ItemId.Codex, codexRuns ? codex?.Show(now) ?? new(null, null, "") : null);
        comeback.IsEnabled = bar.PinnedAway;
        var next = Limits.AskAgain(claude, now);
        if (askAgain.Interval != next) askAgain.Interval = next; // setting it starts over
        limitReset.Stop();
        if (claude?.Five is { } five && five.Resets > now) { limitReset.Interval = five.Resets - now + TimeSpan.FromSeconds(1); limitReset.Start(); }
    }

    // The newest session that has limits in it. Only the end of the file, they can get big.
    static Limits? ReadCodex()
    {
        if (!Directory.Exists(CodexSessions)) return null;
        foreach (var file in new DirectoryInfo(CodexSessions).EnumerateFiles("*.jsonl", SearchOption.AllDirectories).OrderByDescending(f => f.LastWriteTimeUtc).Take(3))
        {
            if (ReadEnd(file.FullName) is { } text && Limits.FromCodex(text.Split('\n')) is { } limits) return limits;
        }
        return null;
    }

    /// <returns>The last megabyte of it. Null if it isn't there, or is being swapped or deleted.</returns>
    static string? ReadEnd(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(-Math.Min(stream.Length, 1 << 20), SeekOrigin.End);
            return new StreamReader(stream).ReadToEnd();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    async void Hear(ClaudeEvent e)
    {
        nint window = await Task.Run(() => ClaudeWindow.Of(e.Process, e.Editor ?? e.Folder));
        waiting.Add(window, e);
        ShowLimits();
        Tell(e);
        Attend();
        if (e.Done) AskUsage(60);
    }

    void Tell(ClaudeEvent e) => bar.Tell(e.Done ? Alert.Done : Alert.Ask, e.Text);

    // With its window already in front, Claude's alert stays until the user does something there.
    void Attend()
    {
        var newest = waiting.Newest;
        if (waiting.Forget() && waiting.Newest != newest)
        {
            if (waiting.Newest is not { } left) { Seen(); return; }
            Tell(left.Event);
        }
        nint window = Native.GetForegroundWindow();
        Native.GetCursorPos(out var mouse);
        bool noticed = waiting.Noticed(window, Native.WindowUnder(mouse), Native.LastInput(), (mouse.X, mouse.Y), Native.AnyPressed());
        if (noticed && !bar.IsMouseOver) { Seen(); return; } // what's done on the sidebar isn't done there
        attention.Interval = TimeSpan.FromSeconds(waiting.In(window) ? 0.2 : 3);
        attention.Start();
    }

    // Going to a Claude window clears everything its sessions had to say.
    void Seen()
    {
        attention.Stop();
        waiting.Clear();
        bar.ClearClaude();
        ShowLimits();
    }

    void AddFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Show new files from this folder" };
        if (dialog.ShowDialog() != true) return;
        bar.Change(bar.Settings with { Folders = [.. (bar.Settings.Folders ?? []).Union([dialog.FolderName], StringComparer.OrdinalIgnoreCase)] });
    }
}
