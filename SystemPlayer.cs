using System.Threading;
using System.Windows.Media.Imaging;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Playback = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

enum MediaKey { Previous, PlayPause, Next }

sealed record Track(string Title, string Artist, string Source, string Status, string AppId = "",
    BitmapSource? Art = null, bool Previous = false, bool Toggle = false, bool Next = false,
    double Position = 0, double Duration = 0, double Rate = 0, long ReadAt = 0)
{
    public static readonly Track Empty = new("No active media", "", "Windows", "Idle");
    public static readonly Track Unavailable = new("Media unavailable", "", "Windows", "Offline");
    public double Elapsed => Math.Clamp(Position + (Environment.TickCount64 - ReadAt) * Rate / 1000, 0, Duration);
}

interface ISystemPlayer : IDisposable
{
    bool Changed { get; }
    Task<Track> Read();
    Task<bool> Send(MediaKey key, string? expectedApp);
}

// All session selection and transport commands go through the Windows media manager.
// Only the current session is observed. No process enumeration, browser or web API.
sealed class SystemPlayer : ISystemPlayer
{
    Manager? manager;
    Session? session;
    volatile bool changed = true;
    bool disposed;
    public bool Changed => changed;

    void CurrentChanged(Manager sender, CurrentSessionChangedEventArgs args) => changed = true;
    void InfoChanged(Session sender, PlaybackInfoChangedEventArgs args) => changed = true;
    void MediaChanged(Session sender, MediaPropertiesChangedEventArgs args) => changed = true;

    void Observe(Session? next)
    {
        if (session == next) return;
        if (session != null)
        {
            try { session.PlaybackInfoChanged -= InfoChanged; } catch { }
            try { session.MediaPropertiesChanged -= MediaChanged; } catch { }
        }
        session = next;
        if (next == null) return;
        next.PlaybackInfoChanged += InfoChanged;
        next.MediaPropertiesChanged += MediaChanged;
    }

    async Task<Session?> Current()
    {
        if (manager == null)
        {
            var requested = await Manager.RequestAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4));
            if (disposed) return null;
            if (manager == null)
            {
                manager = requested;
                manager.CurrentSessionChanged += CurrentChanged;
            }
        }
        return manager.GetCurrentSession();
    }

    static string Clean(string? value)
    {
        var line = (value ?? "").Trim().Replace('\r', ' ').Replace('\n', ' ');
        return line.Length > 240 ? line[..240] + "…" : line;
    }

    internal static string AppName(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return "Windows";
        if (id.Contains('!'))
        {
            try
            {
                var name = Windows.ApplicationModel.AppInfo.GetFromAppUserModelId(id)?.DisplayInfo.DisplayName;
                if (!string.IsNullOrWhiteSpace(name)) return Clean(name);
            }
            catch { } // Some desktop apps advertise a package ID without a registered package.
            id = id.Split('!')[0].Split('_')[0];
        }
        var file = Path.GetFileName(id);
        return Clean(file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? file[..^4] : file);
    }

    static async Task<BitmapSource?> Artwork(IRandomAccessStreamReference? thumbnail)
    {
        if (thumbnail == null) return null;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            using var stream = await thumbnail.OpenReadAsync().AsTask(timeout.Token);
            if (stream.Size is 0 or > 5 * 1024 * 1024) return null;
            using var input = stream.AsStreamForRead();
            var data = new byte[(int)stream.Size];
            await input.ReadExactlyAsync(data, timeout.Token);
            return await Task.Run(() => PageImage.Decode(data, 256));
        }
        catch { return null; } // A missing or unreadable cover must not hide transport controls.
    }

    public async Task<Track> Read()
    {
        changed = false;
        var current = await Current();
        if (disposed) return Track.Empty;
        Observe(current);
        if (current == null) return Track.Empty;
        var info = current.GetPlaybackInfo();
        if (info == null || info.PlaybackStatus == Playback.Closed) return Track.Empty;
        var controls = info.Controls;
        bool playing = info.PlaybackStatus == Playback.Playing;
        var id = current.SourceAppUserModelId;
        double duration = 0, position = 0, rate = 0;
        try
        {
            var line = current.GetTimelineProperties();
            duration = Math.Max(0, (line.EndTime - line.StartTime).TotalSeconds);
            rate = playing ? info.PlaybackRate ?? 1 : 0;
            if (!double.IsFinite(rate)) rate = 0;
            position = (line.Position - line.StartTime).TotalSeconds;
            if (line.LastUpdatedTime > DateTimeOffset.UnixEpoch)
                position += Math.Max(0, (DateTimeOffset.UtcNow - line.LastUpdatedTime).TotalSeconds) * rate;
        }
        catch { duration = 0; } // Live streams may have no timeline.
        long readAt = Environment.TickCount64;
        var media = await current.TryGetMediaPropertiesAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(4));
        string title = Clean(media?.Title), artist = Clean(media?.Artist);
        if (artist.Length == 0) artist = Clean(media?.AlbumArtist);
        var art = await Artwork(media?.Thumbnail);
        return new(title.Length == 0 ? "Untitled media" : title, artist, AppName(id), info.PlaybackStatus.ToString(), id, art,
            controls.IsPreviousEnabled, controls.IsPlayPauseToggleEnabled || (playing ? controls.IsPauseEnabled : controls.IsPlayEnabled),
            controls.IsNextEnabled, position, duration, rate, readAt);
    }

    public async Task<bool> Send(MediaKey key, string? expectedApp)
    {
        var current = await Current();
        if (disposed || current == null || expectedApp != null && current.SourceAppUserModelId != expectedApp) return false;
        var info = current.GetPlaybackInfo();
        var c = info.Controls;
        var action = key switch
        {
            MediaKey.Previous when c.IsPreviousEnabled => current.TrySkipPreviousAsync(),
            MediaKey.Next when c.IsNextEnabled => current.TrySkipNextAsync(),
            MediaKey.PlayPause when c.IsPlayPauseToggleEnabled => current.TryTogglePlayPauseAsync(),
            MediaKey.PlayPause when info.PlaybackStatus == Playback.Playing && c.IsPauseEnabled => current.TryPauseAsync(),
            MediaKey.PlayPause when info.PlaybackStatus != Playback.Playing && c.IsPlayEnabled => current.TryPlayAsync(),
            _ => null
        };
        return action != null && await action.AsTask().WaitAsync(TimeSpan.FromSeconds(4));
    }

    public void Dispose()
    {
        disposed = true;
        Observe(null);
        if (manager != null)
        {
            try { manager.CurrentSessionChanged -= CurrentChanged; } catch { }
            manager = null;
        }
    }
}
