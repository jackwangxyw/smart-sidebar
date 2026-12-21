using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows.Threading;
using Windows.Media.Control;

namespace SmartSidebar;

/// <summary>
/// Follows and controls Apple Music through Windows' media controls. It ignores their seek command,
/// so seeking moves the progress slider in its window, which also works while that is minimized.
/// </summary>
sealed class AppleMusic
{
    readonly Player player;
    readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    GlobalSystemMediaTransportControlsSessionManager? manager;
    GlobalSystemMediaTransportControlsSession? session;
    int reading;
    double? seekTo;
    bool seeking, turning;
    double turns;
    const string Plays = "AMPLibraryAgent"; // the sound comes from this background process, not from AppleMusic.exe

    /// <summary>The track, or whether it's playing, changed.</summary>
    public event Action? Changed;
    /// <summary>Its volume in the Windows mixer, 0 to 1, after <see cref="TurnVolume"/>.</summary>
    public event Action<double?>? VolumeChanged;

    public AppleMusic(Player player) => this.player = player;

    public async Task Start()
    {
        manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        manager.SessionsChanged += (_, _) => dispatcher.BeginInvoke(FindSession);
        FindSession();
    }

    /// <summary>Apple Music puts both in the artist, with a long dash in between.</summary>
    public static (string Artist, string Album) Split(string both)
    {
        int dash = both.IndexOf(" \u2014 ", StringComparison.Ordinal);
        return dash < 0 ? (both, "") : (both[..dash], both[(dash + 3)..]);
    }

    void FindSession()
    {
        if (Ask(manager!.GetSessions) is not { } all) return;
        var now = all.FirstOrDefault(s => s.SourceAppUserModelId.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase));
        if (now == null)
        {
            if (session == null) return;
            (session, player.Track, player.Playing) = (null, null, false);
            Changed?.Invoke();
            return;
        }
        if (session != null) { session.MediaPropertiesChanged -= OnTrack; session.PlaybackInfoChanged -= OnPlayback; }
        session = now;
        session.MediaPropertiesChanged += OnTrack;
        session.PlaybackInfoChanged += OnPlayback;
        ReadPlayback();
        _ = ReadTrack();
    }

    void OnTrack(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs e) => dispatcher.BeginInvoke(() => { _ = ReadTrack(); });
    void OnPlayback(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs e) => dispatcher.BeginInvoke(ReadPlayback);

    void ReadPlayback()
    {
        if (session == null || Ask(session.GetPlaybackInfo) is not { } info) return;
        bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        if (playing == player.Playing) return;
        player.Playing = playing;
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
        catch (COMException) { return; } // Apple Music closed or went on to the next track in the middle of this, and says so with another event
        try { if (about.Thumbnail != null) cover = await ReadCover(about.Thumbnail); }
        catch (Exception e) when (e is COMException or IOException) { } // the song matters more than its cover
        if (mine != reading || from != session) return;
        if (Ask(from.GetTimelineProperties) is not { } time) return;
        var (artist, _) = Split(about.Artist);
        var track = about.Title.Length == 0 ? null : new Track(about.Title, artist, time.EndTime.TotalSeconds, cover?.Item1, cover?.Accent ?? Cover.Accent([]));
        player.Change(track, time.Position.TotalSeconds, Age(time));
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

    static double Age(GlobalSystemMediaTransportControlsSessionTimelineProperties time) => Math.Clamp((DateTimeOffset.Now - time.LastUpdatedTime).TotalSeconds, 0, 24 * 3600);

    /// <summary>Catches up with seeking done in Apple Music itself. Only needed while the music bubble can be seen.</summary>
    public void ReadPosition()
    {
        if (session == null || Ask(session.GetTimelineProperties) is not { } time) return;
        player.Report(time.Position.TotalSeconds, Age(time));
        // after skipping while paused it doesn't tell the length until it plays
        if (player.Track is { } t && time.EndTime.TotalSeconds is > 0 and var length && length != t.Length) { player.Track = t with { Length = length }; Changed?.Invoke(); }
    }

    /// <summary>The button changes right away, and back if Apple Music doesn't do it.</summary>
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
        while (seekTo is { } to) { seekTo = null; await Task.Run(() => MoveSlider(to)); }
        seeking = false;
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
                VolumeChanged?.Invoke(await Task.Run(() => Turn(n)));
            }
        }
        finally { turning = false; }
    }

    static double? Turn(double notches)
    {
        try
        {
            return MixerVolume.Turn(Plays, volume => MixerVolume.Step(volume, notches)); // null: not playing anything yet
        }
        catch (Exception e) when (e is COMException or UnauthorizedAccessException) { return null; } // an output went away in between, or the audio service is restarting
    }

    static void MoveSlider(double to)
    {
        foreach (var process in Process.GetProcessesByName("AppleMusic"))
            using (process)
            {
                if (process.MainWindowHandle == 0) continue;
                try
                {
                    var slider = AutomationElement.FromHandle(process.MainWindowHandle).FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "LCDScrubber"));
                    if (slider == null) continue;
                    var range = (RangeValuePattern)slider.GetCurrentPattern(RangeValuePattern.Pattern);
                    range.SetValue(Math.Clamp(to, range.Current.Minimum, range.Current.Maximum));
                    return;
                }
                catch (Exception e) when (e is ElementNotAvailableException or ElementNotEnabledException or COMException) { } // Apple Music is closing, or between two tracks
            }
    }
}
