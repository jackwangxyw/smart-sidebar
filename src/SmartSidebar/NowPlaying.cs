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
    IReadOnlyList<GlobalSystemMediaTransportControlsSession> all = [];
    GlobalSystemMediaTransportControlsSession? session; // the one it follows
    string? id; // the app that one belongs to
    int reading;
    double? seekTo;
    bool seeking, turning;
    double turns;

    /// <summary>The track, or whether it's playing, changed.</summary>
    public event Action? Changed;
    /// <summary>Its volume in the Windows mixer, 0 to 1, after <see cref="TurnVolume"/>.</summary>
    public event Action<double?>? VolumeChanged;

    public NowPlaying(Player player) => this.player = player;

    public async Task Start()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.SessionsChanged += (_, _) => dispatcher.BeginInvoke(FindSessions);
        manager.CurrentSessionChanged += (_, _) => dispatcher.BeginInvoke(Follow);
        FindSessions();
    }

    /// <summary>Which player to follow: the one that plays, Windows' current one if several do. While nothing plays it stays with the last one.</summary>
    /// <returns>Its place in the list, -1 when there are none.</returns>
    public static int Pick(IReadOnlyList<(string Id, bool Playing)> players, string? current, string? last)
    {
        int Find(string? id, bool playing) => players.ToList().FindIndex(p => p.Playing == playing && (id == null || p.Id == id));
        int[] best = [current == null ? -1 : Find(current, true), last == null ? -1 : Find(last, true), Find(null, true), last == null ? -1 : Find(last, false), current == null ? -1 : Find(current, false)];
        return best.FirstOrDefault(i => i >= 0, players.Count > 0 ? 0 : -1);
    }

    /// <summary>In seconds. A livestream in Chrome ends just before it starts.</summary>
    public static double Length(TimeSpan end) => Math.Max(0, end.TotalSeconds);

    // All of them are watched, so another one that starts to play is noticed.
    void FindSessions()
    {
        if (Ask(manager!.GetSessions) is not { } now) return;
        foreach (var s in all) { s.MediaPropertiesChanged -= OnTrack; s.PlaybackInfoChanged -= OnPlayback; }
        all = now;
        foreach (var s in all) { s.MediaPropertiesChanged += OnTrack; s.PlaybackInfoChanged += OnPlayback; }
        session = null; // these are new objects, also for the same players
        Follow();
    }

    void Follow()
    {
        int at = Pick([.. all.Select(s => (s.SourceAppUserModelId, Ask(s.GetPlaybackInfo) is { } i && Plays(i)))], Ask(manager!.GetCurrentSession)?.SourceAppUserModelId, id);
        var now = at < 0 ? null : all[at];
        if (now != null && now == session) { ReadPlayback(); return; }
        (session, id) = (now, now?.SourceAppUserModelId);
        if (now == null)
        {
            if (player.Track == null) return;
            (player.Track, player.Playing) = (null, false);
            Changed?.Invoke();
            return;
        }
        ReadPlayback();
        _ = ReadTrack();
    }

    static bool Plays(GlobalSystemMediaTransportControlsSessionPlaybackInfo info) => info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

    void OnTrack(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) 
    {
        string from = s.SourceAppUserModelId;
        dispatcher.BeginInvoke(() => { if (session != null && from == id) _ = ReadTrack(); });
    }
    void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => dispatcher.BeginInvoke(Follow);

    void ReadPlayback()
    {
        if (session == null || Ask(session.GetPlaybackInfo) is not { } info) return;
        var c = info.Controls;
        var now = (Plays(info), (c.IsPlaybackPositionEnabled || AppleMusic.Is(id!), c.IsPreviousEnabled, c.IsNextEnabled), info.PlaybackRate is > 0 and var rate ? rate : 1);
        if (now == (player.Playing, player.Can, player.Rate)) return;
        (player.Playing, player.Can, player.Rate) = now;
        Changed?.Invoke();
        ReadPosition();
    }

    async Task ReadTrack()
    {
        int mine = ++reading;
        var from = session!;
        GlobalSystemMediaTransportControlsSessionMediaProperties about;
        (System.Windows.Media.ImageSource, System.Windows.Media.Color Accent)? cover = null;
        try { about = await from.TryGetMediaPropertiesAsync(); }
        catch (COMException) { return; } // it closed or went on to the next track in the middle of this, and says so with another event
        try { if (about.Thumbnail != null) cover = await ReadCover(about.Thumbnail); }
        catch (Exception e) when (e is COMException or IOException) { } // the song matters more than its cover
        if (mine != reading || from != session) return;
        if (Ask(from.GetTimelineProperties) is not { } time) return;
        string artist = AppleMusic.Is(id!) ? AppleMusic.Split(about.Artist).Artist : about.Artist;
        var track = about.Title.Length == 0 ? null : new Track(about.Title, artist, Length(time.EndTime), cover?.Item1, cover?.Accent ?? Cover.Accent([]));
        player.Change(track, time.Position.TotalSeconds, Age(time.LastUpdatedTime, DateTimeOffset.Now) ?? 0);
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
        if (session == null || Ask(session.GetTimelineProperties) is not { } time || Age(time.LastUpdatedTime, DateTimeOffset.Now) is not { } age) return;
        player.Report(time.Position.TotalSeconds, age);
        // after skipping while paused it doesn't tell the length until it plays
        if (player.Track is { } t && Length(time.EndTime) is > 0 and var length && length != t.Length) { player.Track = t with { Length = length }; Changed?.Invoke(); }
    }

    /// <summary>The button changes right away, and back if the player doesn't do it.</summary>
    public async void PlayPause()
    {
        player.Playing = !player.Playing;
        Changed?.Invoke();
        if (session is { } s && !await Did(s.TryTogglePlayPauseAsync)) ReadPlayback();
    }

    public void Skip(int way) { if (session is { } s) _ = Did(way > 0 ? s.TrySkipNextAsync : s.TrySkipPreviousAsync); }

    /// <returns>Null when it's closing or hangs.</returns>
    static T? Ask<T>(Func<T> question) where T : class
    {
        try { return question(); }
        catch (COMException) { return null; }
    }

    static async Task<bool> Did(Func<Windows.Foundation.IAsyncOperation<bool>> command)
    {
        try { return await command(); }
        catch (COMException) { return false; } // it's closing or hangs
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
        if (AppleMusic.Is(id!)) await Task.Run(() => AppleMusic.MoveSlider(to));
        else if (!await Did(() => s.TryChangePlaybackPositionAsync((long)(to * TimeSpan.TicksPerSecond)))) { player.Refused(); ReadPosition(); }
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
