using System.IO;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmartSidebar;

/// <summary>Keeps the shelf up to date: the files on it, or the newest ones from the watched folders while it's empty.</summary>
sealed class Shelf : IDisposable
{
    const int MostRecent = 4;
    readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    readonly DispatcherTimer soon = new() { Interval = TimeSpan.FromMilliseconds(400) }; // one file arriving makes several events
    readonly Dictionary<string, FileSystemWatcher?> watchers = new(StringComparer.OrdinalIgnoreCase); // null = can't be watched, tried again when the sidebar opens
    readonly Dictionary<(string, DateTime), ImageSource?> pictures = [];
    string[] wanted = [], kept = [];
    string? newest;
    Settings? used;
    bool started, busy, again;

    /// <summary>The files to show, and how many are kept. 0 = these are recent files.</summary>
    public event Action<IReadOnlyList<ShelfFile>, int>? Changed;
    /// <summary>A new file is in one of the folders, finished.</summary>
    public event Action? Landed;

    public Shelf() => soon.Tick += (_, _) => { soon.Stop(); Update(); };

    public void Use(Settings s)
    {
        if (used is { } u && (u.Shelf, u.Folders, u.Downloads, u.Screenshots) == (s.Shelf, s.Folders, s.Downloads, s.Screenshots)) return;
        used = s;
        kept = s.Shelf ?? [];
        string?[] all = [s.Downloads ? Files.Downloads : null, s.Screenshots ? Files.Screenshots : null, .. s.Folders ?? []];
        wanted = [.. all.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
        Refresh();
    }

    void Watch(string[] there)
    {
        foreach (string gone in watchers.Keys.Except(there).ToList()) { watchers[gone]?.Dispose(); watchers.Remove(gone); }
        foreach (string folder in there) if (!watchers.ContainsKey(folder)) watchers[folder] = Watcher(folder);
    }

    FileSystemWatcher? Watcher(string folder)
    {
        FileSystemWatcher? w = null;
        try
        {
            w = new(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            w.Created += Later; w.Renamed += Later; w.Deleted += Later; w.Changed += Later;
            w.Error += (_, e) =>
            {
                if (e.GetException() is not InternalBufferOverflowException) dispatcher.BeginInvoke(() => { w.Dispose(); if (watchers.GetValueOrDefault(folder) == w) watchers[folder] = null; });
                Later(w, null); // either the folder is gone, or it was too much at once for it to list, so look for ourselves
            };
            w.EnableRaisingEvents = true;
            return w;
        }
        catch (Exception e) when (e is IOException or ArgumentException) { w?.Dispose(); return null; } // it may not be opened, or went away just now
    }

    void Later(object sender, EventArgs? e) => dispatcher.BeginInvoke(() => { soon.Stop(); soon.Start(); });

    /// <summary>Looks at everything again, also at folders that weren't there or couldn't be watched.</summary>
    public void Refresh()
    {
        foreach (string failed in watchers.Where(w => w.Value == null).Select(w => w.Key).ToList()) watchers.Remove(failed);
        Update();
    }

    async void Update()
    {
        if (busy) { again = true; return; }
        busy = true;
        do
        {
            again = false;
            var (want, keep) = (wanted, kept);
            var (now, recent, there) = await Task.Run(() =>
            {
                string[] now = [.. want.Where(Directory.Exists)]; // a USB stick or network folder can come later
                return (now, Recent.Newest(now, MostRecent), keep.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray());
            });
            Watch(now);
            string[] show = there.Length > 0 ? there[..Math.Min(ShelfPanel.Most, there.Length)] : [.. recent];
            var files = await Task.Run(() => show.Select(Look).ToList());
            if (again) continue;
            Changed?.Invoke(files, there.Length);
            string? top = recent.FirstOrDefault();
            if (started && top != null && top != newest && IsNew(top)) Landed?.Invoke();
            (newest, started) = (top, true);
        } while (again);
        busy = false;
    }

    // Deleting the newest file makes an old one the newest, which isn't news.
    static bool IsNew(string path) => DateTime.UtcNow - Recent.Arrived(new FileInfo(path)) < TimeSpan.FromMinutes(2);

    // Only one refresh runs at a time, so nothing else uses the pictures meanwhile.
    ShelfFile Look(string path)
    {
        var key = (path, File.GetLastWriteTimeUtc(path));
        if (!pictures.TryGetValue(key, out var picture))
        {
            if (pictures.Count > 40) pictures.Clear();
            pictures[key] = picture = Files.Thumbnail(path);
        }
        return ShelfFile.Of(path, picture);
    }

    public void Dispose() { foreach (var w in watchers.Values) w?.Dispose(); }
}
