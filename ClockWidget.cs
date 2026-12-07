using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Widgets;

public sealed class ClockWidget : GlassWindow
{
    readonly TextBlock _time = Ui.Text(44, null, true);
    readonly TextBlock _date = Ui.Text(13, Ui.Sub);
    readonly DispatcherTimer _timer = new();
    static readonly CultureInfo Ru = new("ru-RU");

    public ClockWidget(AppSettings settings) : base("clock", settings, 250, 120)
    {
        _date.Margin = new Thickness(0, 6, 0, 0);
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _time, _date }
        });

        // Таймер просыпается раз в минуту, а не каждую секунду: нагрузка почти нулевая.
        _timer.Tick += (_, _) => Update();
        Closed += (_, _) => _timer.Stop();
        Update();
        _timer.Start();
    }

    void Update()
    {
        var now = DateTime.Now;
        _time.Text = now.ToString("HH:mm", Ru);
        _date.Text = now.ToString("dddd, d MMMM", Ru);
        _timer.Interval = TimeSpan.FromMilliseconds(60000 - now.Second * 1000 - now.Millisecond + 50);
    }
}
