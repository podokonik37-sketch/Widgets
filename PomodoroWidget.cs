using System;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Widgets;

// Таймер для фокуса: 25 минут работы, 5 минут перерыва. Секундный таймер идёт только пока отсчёт запущен.
public sealed class PomodoroWidget : GlassWindow
{
    const int FocusMin = 25, BreakMin = 5;

    readonly TextBlock _time = Ui.Text(44, null, true);
    readonly Border _pFocus, _pBreak, _play, _reset;
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    bool _focus = true, _running;
    TimeSpan _left = TimeSpan.FromMinutes(FocusMin);
    DateTime _endAt;

    public PomodoroWidget(AppSettings settings) : base("pomodoro", settings, 270, 190)
    {
        _pFocus = Ctl.Pill("Фокус", () => SetMode(true));
        _pBreak = Ctl.Pill("Перерыв", () => SetMode(false));
        _play = Ctl.Button(Ctl.Play, 22, true, Toggle);
        _reset = Ctl.Button(Ctl.Reset, 18, false, () => SetMode(_focus));

        _time.HorizontalAlignment = HorizontalAlignment.Center;
        _time.Margin = new Thickness(0, 8, 0, 0);
        var pills = new StackPanel { Orientation = Orientation.Horizontal, Children = { _pFocus, _pBreak } };
        var controls = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 4, 0, 0),
            Children = { _play, _reset }
        };
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { pills, _time, controls }
        });

        _timer.Tick += (_, _) => Tick();
        Closed += (_, _) => _timer.Stop();
        Draw();
    }

    void Tick()
    {
        _left = _endAt - DateTime.Now;
        if (_left <= TimeSpan.Zero)
        {
            SystemSounds.Asterisk.Play();
            SetMode(!_focus); // после сигнала переходим к следующему этапу и ждём нажатия
            return;
        }
        Draw();
    }

    void Toggle()
    {
        if (_running)
        {
            _left = _endAt - DateTime.Now;
            _running = false;
            _timer.Stop();
        }
        else
        {
            _endAt = DateTime.Now + _left;
            _running = true;
            _timer.Start();
        }
        Draw();
    }

    void SetMode(bool focus)
    {
        _focus = focus;
        _running = false;
        _timer.Stop();
        _left = TimeSpan.FromMinutes(focus ? FocusMin : BreakMin);
        Draw();
    }

    void Draw()
    {
        var l = _left < TimeSpan.Zero ? TimeSpan.Zero : _left;
        int total = (int)Math.Ceiling(l.TotalSeconds);
        _time.Text = $"{total / 60:00}:{total % 60:00}";
        ((TextBlock)_play.Child).Text = _running ? Ctl.Pause : Ctl.Play;
        var on = new SolidColorBrush(Color.FromArgb(0x48, 255, 255, 255));
        _pFocus.Background = _focus ? on : Brushes.Transparent;
        _pBreak.Background = _focus ? Brushes.Transparent : on;
    }
}
