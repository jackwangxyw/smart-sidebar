using System.IO;
using System.Windows.Media;
using System.Windows.Threading;

namespace SmartSidebar;

/// <summary>Keeps the shelf up to date: the files on it, or the newest ones from the watched folders while it's empty.</summary>
sealed class Shelf : IDisposable
{
    const int Shown = 4;
    readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    readonly DispatcherTimer soon = new() { Interval = TimeSpan.FromMilliseconds(400) }; // one file arriving makes several events
    readonly List<FileSystemWatcher> watchers = [];
    readonly Dictionary<(string, DateTime), ImageSource?> pictures = [];
    string[] folders = [], kept = [];
    string? newest;
    Settings? used;
    bool started, busy, again;

    /// <summary>The files to show, and how many are kept. 0 = these are recent files.</summary>
    public event Action<IReadOnlyList<ShelfFile>, int>? Changed;
    /// <summary>A new file is in one of the folders, finished.</summary>
    public event Action? Landed;

    public Shelf() => soon.Tick += (_, _) => { soon.Stop(); Refresh(); };

    public void Use(Settings s)
    {
        if (used is { } u && (u.Shelf, u.Folders, u.Downloads, u.Screenshots) == (s.Shelf, s.Folders, s.Downloads, s.Screenshots)) return;
        used = s;
        kept = s.Shelf ?? [];
        string?[] wanted = [s.Downloads ? Files.Downloads : null, s.Screenshots ? Files.Screenshots : null, .. s.Folders ?? []];
        string[] now = [.. wanted.OfType<string>().Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase)];
        if (!now.SequenceEqual(folders)) { folders = now; started = false; Watch(); }
        Refresh();
    }

    void Watch()
    {
        foreach (var w in watchers) w.Dispose();
        watchers.Clear();
        foreach (string folder in folders)
        {
            var w = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite };
            w.Created += Later; w.Renamed += Later; w.Deleted += Later; w.Changed += Later;
            w.Error += (_, _) => Later(w, null); // too much at once for it to list, so look for ourselves
            w.EnableRaisingEvents = true;
            watchers.Add(w);
        }
    }

    void Later(object sender, EventArgs? e) => dispatcher.BeginInvoke(() => { soon.Stop(); soon.Start(); });

    public async void Refresh()
    {
        if (busy) { again = true; return; }
        busy = true;
        do
        {
            again = false;
            var (from, keep) = (folders, kept);
            var (recent, there) = await Task.Run(() => (Recent.Newest(from, Shown), keep.Where(p => File.Exists(p) || Directory.Exists(p)).ToArray()));
            string[] show = there.Length > 0 ? there[..Math.Min(Shown, there.Length)] : [.. recent];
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

    public void Dispose() { foreach (var w in watchers) w.Dispose(); }
}
