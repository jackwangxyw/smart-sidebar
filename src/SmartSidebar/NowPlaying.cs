using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Windows.Media.Control;

namespace SmartSidebar;

/// <summary>
/// Follows and controls whatever plays, through Windows' media controls: a music app, or a website in a browser.
/// </summary>
sealed class NowPlaying
{
    readonly Player player;
    readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    GlobalSystemMediaTransportControlsSessionManager? manager;
    Source[] all = [];
    GlobalSystemMediaTransportControlsSession? session, next; // the one that's shown and gets the clicks, and the one whose song is still being read
    string? id; // the app the first one belongs to
    readonly HashSet<GlobalSystemMediaTransportControlsSession> untitled = []; // there's nothing to show of these
    string? preview; // the title YouTube gives instead of the one that plays
    bool sure; // a window has shown the title that's shown
    readonly DispatcherTimer look = new() { Interval = TimeSpan.FromSeconds(0.5) }; // at the windows' titles, a click on another video changes them half a second later than Windows' media controls
    readonly List<(string App, Track Track)> right = []; // the last ones a window has shown the title of, for when it comes back to one after the mouse was on another
    int reading, read; // the newest song that's being read, and the last one that was
    long newLength = long.MinValue / 2; // when another length came without another title, in milliseconds
    double? seekTo;
    bool seeking, turning;
    double turns;

    /// <summary>
    /// A player and what it last said. Windows frees its old answer without a lock when a new one comes, so asking at that moment crashes the sidebar.
    /// The events of a player come one at a time, each after its answer was swapped: inside them it's safe to ask, anywhere else use what's kept here.
    /// </summary>
    sealed class Source(GlobalSystemMediaTransportControlsSession session, string id)
    {
        public readonly GlobalSystemMediaTransportControlsSession Session = session;
        public readonly string Id = id;
        public GlobalSystemMediaTransportControlsSessionPlaybackInfo? Playback;
        public GlobalSystemMediaTransportControlsSessionTimelineProperties? Time;
    }

    Source? Of(GlobalSystemMediaTransportControlsSession? s) => Array.Find(all, x => x.Session == s);

    /// <summary>The track, or whether it's playing, changed.</summary>
    public event Action? Changed;
    /// <summary>Its volume in the Windows mixer, 0 to 1, after <see cref="TurnVolume"/>.</summary>
    public event Action<double?>? VolumeChanged;

    public NowPlaying(Player player)
    {
        this.player = player;
        look.Tick += (_, _) => Look();
    }

    public async Task Start()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.SessionsChanged += (_, _) => dispatcher.BeginInvoke(FindSessions);
        manager.CurrentSessionChanged += (_, _) => dispatcher.BeginInvoke(Follow);
        FindSessions();
    }

    /// <summary>Which player to follow: the one that plays, Windows' current one if several do. While nothing plays it stays with the last one.</summary>
    /// <param name="lastAt">Where the last one is in the list. -1 when only its id is known.</param>
    /// <returns>Its place in the list, -1 when there are none.</returns>
    public static int Pick(IReadOnlyList<(string Id, bool Playing)> players, string? current, string? last, int lastAt = -1)
    {
        var list = players.ToList();
        bool playing = list.Exists(p => p.Playing);
        string?[] order = playing ? [current, last] : [last, current];
        int Find(string? id) => lastAt >= 0 && list[lastAt] == (id, playing) ? lastAt : list.FindIndex(p => p.Playing == playing && p.Id == id);
        return order.Select(Find).FirstOrDefault(i => i >= 0, list.FindIndex(p => p.Playing == playing));
    }

    static string[] WindowTitles() => [.. Native.TitledWindows().Select(w => w.Title)];

    /// <summary>In seconds. A livestream in Chrome ends just before it starts.</summary>
    public static double Length(TimeSpan end) => Math.Max(0, end.TotalSeconds);

    // All of them are watched, so another one that starts to play is noticed.
    void FindSessions()
    {
        if (Ask(manager!.GetSessions) is not { } now) return;
        foreach (var s in all.Select(x => x.Session).Where(s => !now.Contains(s))) Ask(() => { s.MediaPropertiesChanged -= OnTrack; s.PlaybackInfoChanged -= OnPlayback; s.TimelinePropertiesChanged -= OnTimeline; return s; });
        all = [.. now.Select(s => Of(s) ?? Meet(s)).OfType<Source>()];
        untitled.Clear();
        next = null;
        Follow();
    }

    // The only time it's asked outside an event: one that's paused may never send any.
    Source? Meet(GlobalSystemMediaTransportControlsSession s) =>
        Ask(() => { s.MediaPropertiesChanged += OnTrack; s.PlaybackInfoChanged += OnPlayback; s.TimelinePropertiesChanged += OnTimeline; return s.SourceAppUserModelId; }) is { } app
            ? new(s, app) { Playback = Ask(s.GetPlaybackInfo), Time = Ask(s.GetTimelineProperties) } : null;

    void Follow()
    {
        var titled = all.Where(s => !untitled.Contains(s.Session)).ToArray();
        string? current = Ask(manager!.GetCurrentSession) is { } c ? Ask(() => c.SourceAppUserModelId) : null;
        int at = Pick([.. titled.Select(s => (s.Id, s.Playback is { } i && Plays(i)))], current, id, Array.FindIndex(titled, s => s.Session == session));
        if (at < 0)
        {
            (session, next, id) = (null, null, null);
            Know(null, false);
            if (player.Track == null) return;
            (player.Track, player.Playing) = (null, false);
            Changed?.Invoke();
        }
        else if (titled[at].Session == session)
        {
            if (next != null) { next = null; _ = ReadTrack(session, titled[at].Id); } // its song may have changed while the other one's was being read
            ReadPlayback();
        }
        else if (titled[at].Session != next) _ = ReadTrack(titled[at].Session, titled[at].Id);
    }

    static bool Plays(GlobalSystemMediaTransportControlsSessionPlaybackInfo info) => info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

    void OnTrack(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => dispatcher.BeginInvoke(() =>
    {
        if (untitled.Remove(s)) Follow();
        else if ((s == session && next == null || s == next) && Of(s) is { Id: var app }) _ = ReadTrack(s, app);
    });
    void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e)
    {
        var info = Ask(s.GetPlaybackInfo);
        dispatcher.BeginInvoke(() => { if (Of(s) is { } from) from.Playback = info; Follow(); });
    }
    void OnTimeline(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs e)
    {
        var time = Ask(s.GetTimelineProperties);
        dispatcher.BeginInvoke(() => { if (Of(s) is { } from) from.Time = time; if (s == session && time != null) ReadLength(time); });
    }

    void ReadPlayback()
    {
        if (Of(session)?.Playback is not { } info) return;
        var c = info.Controls;
        var now = (Plays(info), (c.IsPlaybackPositionEnabled || AppleMusic.Is(id!), c.IsPreviousEnabled, c.IsNextEnabled), info.PlaybackRate is > 0 and var rate ? rate : 1);
        if (now == (player.Playing, player.Can, player.Rate)) return;
        (player.Playing, player.Can, player.Rate) = now;
        Watch();
        Changed?.Invoke();
        ReadPosition();
    }

    /// <summary>Reads the player's song and then shows that player. Until then the one before it stays, buttons and all.</summary>
    async Task ReadTrack(GlobalSystemMediaTransportControlsSession from, string app)
    {
        int mine = ++reading;
        bool another = Environment.TickCount64 - newLength < 500; // a hovered video has no length, so this is one that starts
        if (from != session) next = from;
        GlobalSystemMediaTransportControlsSessionMediaProperties? about = null;
        GlobalSystemMediaTransportControlsSessionTimelineProperties? time = null;
        (System.Windows.Media.ImageSource, System.Windows.Media.Color Accent)? cover = null;
        try
        {
            about = await from.TryGetMediaPropertiesAsync();
            try { if (about.Thumbnail != null) cover = await ReadCover(about.Thumbnail); }
            catch (Exception e) when (Expected(e)) { } // the song matters more than its cover
            time = Of(from)?.Time;
        }
        catch (Exception e) when (Expected(e)) { } // it closed or went on to the next track in the middle of this, and says so with another event
        if (mine != reading) return;
        read = mine;
        if (from != session && from != next) return;
        next = null; // if it couldn't be read, the next event tries again
        if (about == null || time == null) return;
        if (about.Title.Length == 0) { untitled.Add(from); Follow(); return; }
        if (!another) Remember(); // otherwise it already has the length of the next one
        var windows = WindowTitles();
        double length = Length(time.EndTime);
        bool browser = PlayerApp.MaybeBrowser(app);
        var (shown, known) = app == id && !another && player.Track is { } t && YouTube.SameLength(t.Length, length) ? (t, sure)
            : right.FindLast(r => r.App == app && YouTube.SameLength(r.Track.Length, length) && (app != id || YouTube.Shows(r.Track.Title, windows))).Track is { } before ? (before, true)
            : (null, false);
        string title = YouTube.Playing(about.Title, length, shown, known, browser, windows);
        (session, id) = (from, app);
        Know(title == about.Title ? null : about.Title, YouTube.Shows(title, windows) || known && title == shown?.Title);
        ReadPlayback();
        string artist = AppleMusic.Is(app) ? AppleMusic.Split(about.Artist).Artist : about.Artist;
        var track = preview == null ? new Track(title, artist, length, cover?.Item1, cover?.Accent ?? Cover.Accent([])) : shown! with { Length = length };
        player.Change(track, time.Position.TotalSeconds, Age(time.LastUpdatedTime, DateTimeOffset.Now) ?? 0);
        Changed?.Invoke();
    }

    void Know(string? preview, bool sure)
    {
        (this.preview, this.sure) = (preview, sure);
        look.Stop();
        Watch();
    }

    // Nothing to look for while it's paused.
    void Watch() => look.IsEnabled = player.Playing && (preview != null || !sure && id != null && PlayerApp.MaybeBrowser(id));

    void Remember()
    {
        if (!sure || player.Track is not { } track || id is not { } app) return;
        right.RemoveAll(r => r.App == app && r.Track.Title == track.Title);
        right.Add((app, track));
        if (right.Count > 5) right.RemoveAt(0);
    }

    void Look()
    {
        if (read != reading) return;
        var windows = WindowTitles();
        if (preview != null && YouTube.Shows(preview, windows)) { _ = ReadTrack(session!, id!); return; } // it was clicked
        if (sure) return;
        if (!YouTube.Shows(player.Track!.Title, windows))
        {
            // It started after the mouse was on a video, and now it's on another one. A window only has the title.
            if (preview == null || YouTube.Front(windows) is not { } title) return;
            var before = right.FindLast(r => r.App == id && YouTube.Shows(r.Track.Title, [title + " - YouTube"])).Track;
            player.Track = (before ?? new(title, "", 0, null, Cover.Accent([]))) with { Length = player.Track.Length };
        }
        Know(preview, true);
        Remember();
        Changed?.Invoke();
    }

    static async Task<(System.Windows.Media.ImageSource, System.Windows.Media.Color)?> ReadCover(Windows.Storage.Streams.IRandomAccessStreamReference from)
    {
        using var stream = await from.OpenReadAsync();
        var bytes = new MemoryStream();
        await stream.AsStreamForRead().CopyToAsync(bytes);
        bytes.Position = 0;
        return await Task.Run(() => Cover.Read(bytes));
    }

    /// <summary>How many seconds ago the player said where it is. Null when it never did: Windows then gives a date centuries ago.</summary>
    public static double? Age(DateTimeOffset said, DateTimeOffset now) => said.Year < 2000 ? null : Math.Max(0, (now - said).TotalSeconds);

    /// <summary>Catches up with seeking done in the player itself. Only needed while the music bubble can be seen.</summary>
    public void ReadPosition()
    {
        if (Of(session)?.Time is not { } time || Age(time.LastUpdatedTime, DateTimeOffset.Now) is not { } age) return;
        player.Report(time.Position.TotalSeconds, age);
        ReadLength(time);
    }

    void ReadLength(GlobalSystemMediaTransportControlsSessionTimelineProperties time)
    {
        if (read != reading) return; // the song that's being read brings its own
        // after skipping while paused it doesn't tell the length until it plays
        if (player.Track is not { } t || Length(time.EndTime) is not (> 0 and var length) || length == t.Length) return;
        bool same = YouTube.SameLength(length, t.Length);
        if (preview != null && !same) { _ = ReadTrack(session!, id!); return; } // the video that was pointed at plays now
        if (!same) newLength = Environment.TickCount64;
        player.Track = t with { Length = length };
        Changed?.Invoke();
    }

    /// <summary>The button changes right away, and back if the player doesn't do it.</summary>
    public async void PlayPause()
    {
        player.Playing = !player.Playing;
        Changed?.Invoke();
        if (session is { } s && !await Did(s.TryTogglePlayPauseAsync)) ReadPlayback();
    }

    public void Skip(int way) { if (session is { } s) _ = Did(way > 0 ? s.TrySkipNextAsync : s.TrySkipPreviousAsync); }

    /// <summary>What asking a player can end in when it's closing, hangs, or can't read its own file.</summary>
    public static bool Expected(Exception e) => e is COMException or IOException or UnauthorizedAccessException or ObjectDisposedException or OperationCanceledException;

    /// <returns>Null when it's closing or hangs.</returns>
    static T? Ask<T>(Func<T> question) where T : class
    {
        try { return question(); }
        catch (Exception e) when (Expected(e)) { return null; }
    }

    static async Task<bool> Did(Func<Windows.Foundation.IAsyncOperation<bool>> command)
    {
        try { return await command(); }
        catch (Exception e) when (Expected(e)) { return false; }
    }

    /// <summary>While one jump is under way only the newest one waits, so fast scrolling can't pile up.</summary>
    public async void Seek(double seconds)
    {
        seekTo = seconds;
        if (seeking) return;
        seeking = true;
        while (seekTo is { } to) { seekTo = null; await Jump(to); }
        seeking = false;
    }

    async Task Jump(double to)
    {
        if (session is not { } s) return;
        bool did = AppleMusic.Is(id!) ? await Task.Run(() => AppleMusic.MoveSlider(to)) : await Did(() => s.TryChangePlaybackPositionAsync((long)(to * TimeSpan.TicksPerSecond)));
        if (!did && seekTo == null) { player.Refused(); Changed?.Invoke(); } // a newer jump may still work
    }

    /// <summary>Its own volume in the Windows mixer, so only the music gets quieter. Wheel notches add up while one change is under way.</summary>
    public async void TurnVolume(double notches)
    {
        turns += notches;
        if (turning) return;
        turning = true;
        try
        {
            while (turns != 0)
            {
                double n = turns;
                turns = 0;
                VolumeChanged?.Invoke(id is { } app ? await Task.Run(() => Turn(app, n)) : null);
            }
        }
        finally { turning = false; }
    }

    static double? Turn(string app, double notches)
    {
        try
        {
            return MixerVolume.Turn(PlayerApp.Of(app), volume => MixerVolume.Step(volume, notches)); // null: not playing anything yet
        }
        catch (Exception e) when (MixerVolume.Expected(e)) { return null; } // no outputs at all right now, or the audio service is restarting
    }
}
