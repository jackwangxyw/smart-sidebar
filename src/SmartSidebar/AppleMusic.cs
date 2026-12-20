using System.Diagnostics;
using System.IO;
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
    bool seeking;

    /// <summary>The track, or whether it's playing, changed.</summary>
    public event Action? Changed;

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
        var now = manager!.GetSessions().FirstOrDefault(s => s.SourceAppUserModelId.Contains("AppleMusic", StringComparison.OrdinalIgnoreCase));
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
        if (session == null) return;
        bool playing = session.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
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
        try
        {
            about = await from.TryGetMediaPropertiesAsync();
            if (about.Thumbnail != null)
            {
                using var stream = await about.Thumbnail.OpenReadAsync();
                var bytes = new MemoryStream();
                await stream.AsStreamForRead().CopyToAsync(bytes);
                bytes.Position = 0;
                if (bytes.Length > 0) cover = await Task.Run(() => Cover.Read(bytes));
            }
        }
        catch (Exception e) when (e is System.Runtime.InteropServices.COMException or FileFormatException or NotSupportedException)
        {
            return; // Apple Music closed or went on to the next track in the middle of this, and says so with another event
        }
        if (mine != reading || from != session) return;
        var time = from.GetTimelineProperties();
        var (artist, _) = Split(about.Artist);
        var track = about.Title.Length == 0 ? null : new Track(about.Title, artist, time.EndTime.TotalSeconds, cover?.Item1, cover?.Accent ?? Cover.Accent([]));
        player.Change(track, time.Position.TotalSeconds, Age(time));
        Changed?.Invoke();
    }

    static double Age(GlobalSystemMediaTransportControlsSessionTimelineProperties time) => Math.Clamp((DateTimeOffset.Now - time.LastUpdatedTime).TotalSeconds, 0, 24 * 3600);

    /// <summary>Catches up with seeking done in Apple Music itself. Only needed while the music bubble can be seen.</summary>
    public void ReadPosition()
    {
        if (session?.GetTimelineProperties() is not { } time) return;
        player.Report(time.Position.TotalSeconds, Age(time));
        // after skipping while paused it doesn't tell the length until it plays
        if (player.Track is { } t && time.EndTime.TotalSeconds is > 0 and var length && length != t.Length) { player.Track = t with { Length = length }; Changed?.Invoke(); }
    }

    public void PlayPause() { player.Playing = !player.Playing; Changed?.Invoke(); _ = session?.TryTogglePlayPauseAsync(); }
    public void Skip(int way) => _ = way > 0 ? session?.TrySkipNextAsync() : session?.TrySkipPreviousAsync();

    /// <summary>While one jump is under way only the newest one waits, so fast scrolling can't pile up.</summary>
    public async void Seek(double seconds)
    {
        seekTo = seconds;
        if (seeking) return;
        seeking = true;
        while (seekTo is { } to) { seekTo = null; await Task.Run(() => MoveSlider(to)); }
        seeking = false;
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
                catch (Exception e) when (e is ElementNotAvailableException or ElementNotEnabledException) { } // Apple Music is closing, or between two tracks
            }
    }
}
