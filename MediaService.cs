using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;

namespace Widgets;

public sealed record MediaInfo(
    bool HasSession, string Title, string Artist, string App, bool Playing,
    bool CanPrev, bool CanNext, double Position, double Duration, DateTime At, BitmapSource? Cover,
    bool CanSeek = false, double Start = 0);

// Читает "что сейчас играет" из системного канала мультимедиа Windows (тот же, что показывает карточку
// при нажатии громкости). Работает для Spotify, Dotify и других плееров. Данные приходят событиями,
// никакого постоянного опроса, поэтому нагрузка нулевая.
public sealed class MediaWatcher : IDisposable
{
    public static readonly MediaInfo Empty = new(false, "Ничего не играет", "Включи музыку в любом плеере",
        "", false, false, false, 0, 0, DateTime.Now, null);

    GlobalSystemMediaTransportControlsSessionManager? _mgr;
    readonly List<Session> _subs = new();
    readonly Dispatcher _ui;
    Session? _cur;
    int _gen;
    bool _disposed;
    string _coverKey = "";
    BitmapSource? _coverCache;

    public event Action<MediaInfo>? Changed;

    public MediaWatcher()
    {
        _ui = Dispatcher.CurrentDispatcher;
        _ = Start();
    }

    async Task Start()
    {
        try
        {
            _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _mgr.SessionsChanged += (_, _) => { Resubscribe(); Refresh(); };
            _mgr.CurrentSessionChanged += (_, _) => Refresh();
            Resubscribe();
            Refresh();
        }
        catch (Exception e)
        {
            Log.Once("плеер: не удалось подключиться к системе: " + e.Message);
            Publish(Empty);
        }
    }

    void OnMedia(Session s, MediaPropertiesChangedEventArgs a) => Refresh();
    void OnPlayback(Session s, PlaybackInfoChangedEventArgs a) => Refresh();
    void OnTimeline(Session s, TimelinePropertiesChangedEventArgs a) => Refresh();

    void Resubscribe()
    {
        lock (_subs)
        {
            foreach (var s in _subs)
            {
                try
                {
                    s.MediaPropertiesChanged -= OnMedia;
                    s.PlaybackInfoChanged -= OnPlayback;
                    s.TimelinePropertiesChanged -= OnTimeline;
                }
                catch { }
            }
            _subs.Clear();
            if (_mgr == null || _disposed) return;
            foreach (var s in _mgr.GetSessions())
            {
                try
                {
                    s.MediaPropertiesChanged += OnMedia;
                    s.PlaybackInfoChanged += OnPlayback;
                    s.TimelinePropertiesChanged += OnTimeline;
                    _subs.Add(s);
                }
                catch { }
            }
        }
    }

    async void Refresh()
    {
        int gen = Interlocked.Increment(ref _gen);
        try
        {
            await Task.Delay(120); // события приходят пачками: ждём и берём последнее
            if (gen != _gen || _disposed) return;
            var info = await Build();
            if (gen != _gen || _disposed) return;
            Publish(info);
        }
        catch (Exception e) { Log.Once("плеер: " + e.Message); }
    }

    // Выбираем, что показывать: сначала то, что играет в Spotify/Dotify, потом любое играющее, потом текущее.
    Session? Pick()
    {
        if (_mgr == null) return null;
        var all = _mgr.GetSessions().ToList();
        bool IsMusic(Session s)
        {
            var id = s.SourceAppUserModelId ?? "";
            return id.Contains("spotify", StringComparison.OrdinalIgnoreCase)
                || id.Contains("dotify", StringComparison.OrdinalIgnoreCase);
        }
        bool IsPlaying(Session s)
        {
            try { return s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
            catch { return false; }
        }
        return all.FirstOrDefault(s => IsMusic(s) && IsPlaying(s))
            ?? all.FirstOrDefault(IsPlaying)
            ?? all.FirstOrDefault(IsMusic)
            ?? _mgr.GetCurrentSession();
    }

    async Task<MediaInfo> Build()
    {
        var s = Pick();
        _cur = s;
        if (s == null) return Empty;

        var props = await s.TryGetMediaPropertiesAsync();
        var pb = s.GetPlaybackInfo();
        var tl = s.GetTimelineProperties();

        bool playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        Log.Once("плеер: " + s.SourceAppUserModelId + ", перемотка разрешена: " + pb.Controls.IsPlaybackPositionEnabled);
        double pos = (tl.Position - tl.StartTime).TotalSeconds;
        double dur = (tl.EndTime - tl.StartTime).TotalSeconds;
        var at = tl.LastUpdatedTime.LocalDateTime;
        if (at.Year < 2000 || at > DateTime.Now.AddSeconds(5)) at = DateTime.Now;

        string title = props.Title ?? "";
        string artist = props.Artist ?? "";
        string key = title + "|" + artist;
        if (key != _coverKey || _coverCache == null)
        {
            _coverKey = key;
            _coverCache = props.Thumbnail != null ? await LoadCover(props.Thumbnail) : null;
        }

        return new MediaInfo(true, title, artist, AppName(s.SourceAppUserModelId), playing,
            pb.Controls.IsPreviousEnabled, pb.Controls.IsNextEnabled, pos, dur, at, _coverCache,
            pb.Controls.IsPlaybackPositionEnabled, tl.StartTime.TotalSeconds);
    }

    static async Task<BitmapSource?> LoadCover(IRandomAccessStreamReference thumb)
    {
        try
        {
            using var rs = await thumb.OpenReadAsync();
            uint size = (uint)rs.Size;
            if (size == 0) return null;
            using var reader = new DataReader(rs.GetInputStreamAt(0));
            await reader.LoadAsync(size);
            var bytes = new byte[size];
            reader.ReadBytes(bytes);

            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.DecodePixelWidth = 192;
            bi.StreamSource = new MemoryStream(bytes);
            bi.EndInit();
            bi.Freeze();
            return bi;
        }
        catch { return null; }
    }

    static string AppName(string? id)
    {
        id ??= "";
        if (id.Contains("spotify", StringComparison.OrdinalIgnoreCase)) return "Spotify";
        if (id.Contains("dotify", StringComparison.OrdinalIgnoreCase)) return "Dotify";
        var name = id.Split('!')[0].Split('\\').Last();
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return name;
    }

    void Publish(MediaInfo info) =>
        _ui.BeginInvoke(new Action(() => { if (!_disposed) Changed?.Invoke(info); }));

    static void Safe(Func<Windows.Foundation.IAsyncOperation<bool>?> call)
    {
        try { _ = call(); } catch (Exception e) { Log.Once("плеер: команда не сработала: " + e.Message); }
    }

    public void PlayPause() => Safe(() => _cur?.TryTogglePlayPauseAsync());
    public void Next() => Safe(() => _cur?.TrySkipNextAsync());
    public async void Seek(double seconds)
    {
        try
        {
            var s = _cur;
            if (s == null) return;
            bool ok = await s.TryChangePlaybackPositionAsync((long)(seconds * 10_000_000));
            Log.Once("плеер: перемотка " + (ok ? "выполнена" : "отклонена плеером"));
        }
        catch (Exception e) { Log.Once("плеер: перемотка не удалась: " + e.Message); }
    }
    public void Prev() => Safe(() => _cur?.TrySkipPreviousAsync());

    public void Dispose()
    {
        _disposed = true;
        Resubscribe(); // отписывается от всех сессий
    }
}
