using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Threading.Tasks;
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

    // караоке: текст песни, строки подсвечиваются по времени
    readonly Border _lyricsToggle;
    readonly Grid _lyricsBox = new() { Height = 150, Margin = new Thickness(0, 10, 0, 0), ClipToBounds = true, Visibility = Visibility.Collapsed };
    readonly TextBlock[] _ly = new TextBlock[5];
    bool _karaoke;
    string _lyricsKey = "";
    string _lyricsNote = "";
    LyricsResult? _lyrics;
    StackPanel? _lyricsLines;
    string _lyAnim = "slide";   // как меняется строка: slide, fade, none
    double _lyShift;            // сдвиг текста по времени, секунды
    int _lineIdx = -2;     // -2: надо перерисовать строки, -3: показана заметка ("Ищу текст…")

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
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(_cover);
        head.Children.Add(texts);

        // переключатель "Текст": включён, и виджет становится больше, чтобы вместился текст песни
        var tt = Ui.Text(11, null, true);
        tt.Text = "Текст";
        _lyricsToggle = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(9, 3, 9, 3),
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Top,
            Cursor = Cursors.Hand,
            ToolTip = "Показать текст песни (караоке)",
            Child = tt
        };
        _lyricsToggle.MouseLeftButtonDown += (_, e) => e.Handled = true; // клик не тащит окно
        _lyricsToggle.MouseLeftButtonUp += (_, _) => SetKaraoke(!_karaoke);
        Grid.SetColumn(_lyricsToggle, 2);
        head.Children.Add(_lyricsToggle);

        // пять строк текста: две прошедшие, текущая, две следующие
        _lyricsLines = new StackPanel { VerticalAlignment = VerticalAlignment.Center, RenderTransform = new TranslateTransform() };
        for (int k = 0; k < 5; k++)
        {
            var tb = k == 2 ? Ui.Text(17, null, true) : Ui.Text(k == 1 || k == 3 ? 13 : 12, Ui.Sub);
            tb.TextAlignment = TextAlignment.Center;
            tb.TextWrapping = TextWrapping.Wrap;
            tb.HorizontalAlignment = HorizontalAlignment.Center;
            tb.Margin = new Thickness(0, 3, 0, 3);
            if (k == 0 || k == 4) tb.Opacity = 0.55;
            _ly[k] = tb;
            _lyricsLines.Children.Add(tb);
        }
        _lyricsBox.Children.Add(_lyricsLines);
        OnStyled();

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
            Children = { head, _lyricsBox, timeRow, controls }
        });

        _karaoke = GetData("karaoke") == "1";
        ApplyKaraokeLayout();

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
        EnsureLyrics();
        UpdateProgress();
    }

    // ---- караоке ----
    void SetKaraoke(bool on)
    {
        _karaoke = on;
        SetData("karaoke", on ? "1" : "0");
        ApplyKaraokeLayout();
        _lyricsKey = "";   // при включении ищем текст заново (из памяти, если уже искали)
        EnsureLyrics();
        UpdateProgress();
    }

    void ApplyKaraokeLayout()
    {
        _lyricsBox.Visibility = _karaoke ? Visibility.Visible : Visibility.Collapsed;
        _lyricsToggle.Background = new SolidColorBrush(Color.FromArgb(_karaoke ? (byte)0x66 : (byte)0x26, 255, 255, 255));
        _tick.Interval = _karaoke ? TimeSpan.FromMilliseconds(250) : TimeSpan.FromSeconds(1);
        // без текста виджет такой же, как был; с текстом шире и выше
        if (_karaoke) SetBaseSize(370, 355); else SetBaseSize(330, 195);
    }

    void EnsureLyrics()
    {
        if (!_karaoke) return;
        string key = _info.HasSession ? _info.Artist + "|" + _info.Title : "";
        if (key == _lyricsKey) return;
        _lyricsKey = key;
        _lyrics = null;
        if (key == "") { _lyricsNote = "Включи музыку, и здесь появится текст"; ShowNote(); return; }
        _lyricsNote = "Ищу текст…";
        ShowNote();
        _ = LoadLyricsAsync(key, _info);
    }

    async Task LoadLyricsAsync(string key, MediaInfo info)
    {
        var res = await Lyrics.Find(info.Artist, info.Title, info.Duration);
        if (key != _lyricsKey) return;   // песня уже сменилась
        _lyrics = res;
        if (res?.Lines != null) _lyricsNote = "";
        else if (res == null) _lyricsNote = "Текст не нашёлся";
        else if (res.Instrumental) _lyricsNote = "Без слов";
        else _lyricsNote = "Для этой песни нет текста с отметками времени";
        _lineIdx = -2;
        UpdateLyrics(Pos());
    }

    void ShowNote()
    {
        for (int k = 0; k < 5; k++) _ly[k].Text = k == 2 ? _lyricsNote : "";
        _lineIdx = -3;
    }

    void UpdateLyrics(double pos)
    {
        if (!_karaoke) return;
        var lines = _lyrics?.Lines;
        if (lines == null) { if (_lineIdx != -3) ShowNote(); return; }

        // номер последней строки, время которой уже наступило (чуть раньше, чтобы слова не опаздывали)
        double t = pos + 0.25 + _lyShift;
        int idx = -1, lo = 0, hi = lines.Count - 1;
        while (lo <= hi)
        {
            int mid = (lo + hi) / 2;
            if (lines[mid].Time <= t) { idx = mid; lo = mid + 1; } else hi = mid - 1;
        }
        if (idx == _lineIdx) return;
        int prev = _lineIdx;
        _lineIdx = idx;
        for (int k = 0; k < 5; k++)
        {
            int i = idx + k - 2;
            string txt = i >= 0 && i < lines.Count ? lines[i].Text : "";
            if (k == 2 && idx >= 0 && txt.Length == 0) txt = "♪";
            _ly[k].Text = txt;
        }
        if (prev >= -1 && _lyAnim != "none") AnimateLine();   // не при первом показе и не после заметки
    }

    // Новая строка плавно выезжает снизу и проявляется.
    void AnimateLine()
    {
        if (_lyAnim == "slide" && _lyricsLines?.RenderTransform is TranslateTransform tr)
            tr.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(18, 0, TimeSpan.FromMilliseconds(380)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        _ly[2].BeginAnimation(UIElement.OpacityProperty,
            new DoubleAnimation(0.2, 1, TimeSpan.FromMilliseconds(_lyAnim == "fade" ? 500 : 320)));
    }

    // Настройки текста песни из каталога: размер, цвет текущей строки, анимация, сдвиг по времени.
    protected override void OnStyled()
    {
        if (_ly[2] == null) return;   // окно ещё собирается
        int size = int.TryParse(GetData("ly_size", "1"), out var sz) ? Math.Clamp(sz, 0, 2) : 1;
        double[] cur = { 15, 17, 20 }, near = { 12, 13, 15 }, far = { 11, 12, 13 };
        _ly[2].FontSize = cur[size];
        _ly[1].FontSize = near[size];
        _ly[3].FontSize = near[size];
        _ly[0].FontSize = far[size];
        _ly[4].FontSize = far[size];
        Brush fg = Brushes.White;
        var hex = GetData("ly_color");
        if (hex != "")
        {
            try { fg = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); } catch { }
        }
        _ly[2].Foreground = fg;
        _lyAnim = GetData("ly_anim", "slide");
        _lyShift = double.TryParse(GetData("ly_shift", "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out var sh)
            ? Math.Clamp(sh, -3, 3) : 0;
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
        UpdateLyrics(pos);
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
