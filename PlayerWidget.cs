using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Widgets;

public sealed class PlayerWidget : GlassWindow
{
    readonly Border _cover = new() { Width = 64, Height = 64, CornerRadius = new CornerRadius(10), Background = Ui.Track };
    readonly TextBlock _title = Ui.Text(15, null, true);
    readonly TextBlock _artist = Ui.Text(13, Ui.Sub);
    readonly TextBlock _app = Ui.Text(11, Ui.Sub);
    readonly TextBlock _tCur = Ui.Text(11, Ui.Sub);
    readonly TextBlock _tTot = Ui.Text(11, Ui.Sub);
    readonly SeekBar _seek = new();
    readonly Border _prev, _play, _next;
    readonly MediaWatcher _media;
    readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
    MediaInfo _info = MediaWatcher.Empty;
    bool _showRemaining;

    public PlayerWidget(AppSettings settings) : base("player", settings, 330, 195)
    {
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        _artist.TextTrimming = TextTrimming.CharacterEllipsis;
        _app.Margin = new Thickness(0, 2, 0, 0);

        _media = new MediaWatcher();
        _prev = Ctl.Button(Ctl.Prev, 20, false, () => _media.Prev());
        _play = Ctl.Button(Ctl.Play, 24, true, () => _media.PlayPause());
        _next = Ctl.Button(Ctl.Next, 20, false, () => _media.Next());

        var texts = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            Children = { _title, _artist, _app }
        };
        Grid.SetColumn(texts, 1);
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.Children.Add(_cover);
        head.Children.Add(texts);

        // слева текущее время, справа общая длина (клик по ней переключает на "осталось")
        _tCur.MinWidth = 34;
        _tCur.Margin = new Thickness(0, 0, 8, 0);
        _tCur.VerticalAlignment = VerticalAlignment.Center;
        _tTot.MinWidth = 40;
        _tTot.TextAlignment = TextAlignment.Right;
        _tTot.Margin = new Thickness(8, 0, 0, 0);
        _tTot.VerticalAlignment = VerticalAlignment.Center;
        _tTot.Cursor = Cursors.Hand;
        _tTot.ToolTip = "Нажми: общая длина или сколько осталось";
        _tTot.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _tTot.MouseLeftButtonUp += (_, _) => { _showRemaining = !_showRemaining; ShowTimes(Pos()); };

        var timeRow = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        timeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        timeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        timeRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(_seek, 1);
        Grid.SetColumn(_tTot, 2);
        timeRow.Children.Add(_tCur);
        timeRow.Children.Add(_seek);
        timeRow.Children.Add(_tTot);

        _seek.Scrub += f => ShowTimes(f * _info.Duration);
        _seek.Commit += f =>
        {
            double sec = f * _info.Duration;
            _media.Seek(_info.Start + sec);
            _info = _info with { Position = sec, At = DateTime.Now };
            UpdateProgress();
        };

        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 6, 0, 0),
            Children = { _prev, _play, _next }
        };
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { head, timeRow, controls }
        });

        _media.Changed += OnInfo;
        _tick.Tick += (_, _) => UpdateProgress();
        Closed += (_, _) => { _tick.Stop(); _media.Changed -= OnInfo; _media.Dispose(); };
        OnInfo(MediaWatcher.Empty);
    }

    void OnInfo(MediaInfo info)
    {
        _info = info;
        _title.Text = info.Title;
        _artist.Text = info.Artist;
        _app.Text = info.App;
        ((TextBlock)_play.Child).Text = info.Playing ? Ctl.Pause : Ctl.Play;
        _prev.Opacity = info.HasSession && info.CanPrev ? 1 : 0.4;
        _next.Opacity = info.HasSession && info.CanNext ? 1 : 0.4;
        _play.Opacity = info.HasSession ? 1 : 0.4;
        _seek.Seekable = info.HasSession && info.CanSeek && info.Duration > 0;
        _seek.ToolTip = info.HasSession && !info.CanSeek ? "Этот плеер не разрешает перематывать через Windows" : null;

        if (info.Cover != null)
        {
            _cover.Child = null;
            _cover.Background = new ImageBrush(info.Cover) { Stretch = Stretch.UniformToFill };
        }
        else
        {
            _cover.Background = Ui.Track;
            _cover.Child = Ctl.Glyph(Ctl.Music, 26);
        }

        // таймер нужен только пока что-то играет
        if (info.Playing) _tick.Start(); else _tick.Stop();
        UpdateProgress();
    }

    double Pos()
    {
        double pos = _info.Position;
        if (_info.Playing) pos += (DateTime.Now - _info.At).TotalSeconds;
        return Math.Clamp(pos, 0, Math.Max(_info.Duration, 0));
    }

    void UpdateProgress()
    {
        if (_seek.Dragging) return; // пока тянут полоску, не двигаем её сами
        double pos = Pos();
        _seek.SetFraction(_info.Duration > 0 ? pos / _info.Duration : 0);
        ShowTimes(pos);
    }

    void ShowTimes(double pos)
    {
        double dur = _info.Duration;
        _tCur.Text = Fmt(pos);
        _tTot.Text = dur <= 0 ? "" : _showRemaining ? "-" + Fmt(dur - pos) : Fmt(dur);
    }

    static string Fmt(double sec)
    {
        int s = (int)Math.Max(0, sec);
        int h = s / 3600, m = s % 3600 / 60, r = s % 60;
        return h > 0 ? $"{h}:{m:00}:{r:00}" : $"{m}:{r:00}";
    }
}
