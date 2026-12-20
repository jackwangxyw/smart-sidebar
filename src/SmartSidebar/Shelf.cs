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
    readonly Dictionary<string, FileSystemWatcher?> watchers = new(StringComparer.OrdinalIgnoreCase); // of the folders that are there. null = can't be watched, tried again when the sidebar opens
    readonly HashSet<string> checking = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<(string, DateTime), ImageSource?> pictures = [];
    string[] wanted = [], kept = [];
    string? newest;
    Settings? used;
    bool started, busy, again;

    /// <summary>The files to show, and how many are kept. 0 = these are recent files.</summary>
    public event Action<IReadOnlyList<ShelfFile>, int>? Changed;
    /// <summary>A new file is in one of the folders, finished.</summary>
    public event Action? Landed;

    public Shelf() => soon.Tick += (_, _) => { soon.Stop(); LookAgain(); };

    public void Use(Settings s)
    {
        if (used is { } u && (u.Shelf, u.Folders, u.Downloads, u.Screenshots) == (s.Shelf, s.Folders, s.Downloads, s.Screenshots)) return;
        used = s;
        kept = s.Shelf ?? [];
        string?[] all = [s.Downloads ? Files.Downloads : null, s.Screenshots ? Files.Screenshots : null, .. s.Folders ?? []];
        wanted = [.. all.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
        foreach (string old in watchers.Keys.Except(wanted).ToList()) Drop(old);
        Refresh();
    }

    // Each folder by itself, because one that's on a server that's off takes long to answer.
    async void Check(string folder)
    {
        if (!checking.Add(folder)) return;
        bool there = await Task.Run(() => Directory.Exists(folder)) && wanted.Contains(folder);
        checking.Remove(folder);
        if (there == watchers.ContainsKey(folder)) return;
        if (there) { watchers[folder] = Watcher(folder); started = false; } else Drop(folder);
        Update();
    }

    void Drop(string folder) { watchers[folder]?.Dispose(); watchers.Remove(folder); }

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

    /// <summary>Looks at everything again, also at folders that couldn't be watched.</summary>
    public void Refresh()
    {
        foreach (string failed in watchers.Where(w => w.Value == null).Select(w => w.Key).ToList()) Drop(failed);
        LookAgain();
    }

    void LookAgain() { foreach (string folder in wanted) Check(folder); Update(); }

    async void Update()
    {
        if (busy) { again = true; return; }
        busy = true;
        do
        {
            again = false;
            string[] from = [.. watchers.Keys], keep = kept;
            var (recent, there) = await Task.Run(() => (Recent.Newest(from, MostRecent), keep.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray()));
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
