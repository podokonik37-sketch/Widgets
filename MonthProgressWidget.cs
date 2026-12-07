using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Widgets;

public sealed class MonthProgressWidget : GlassWindow
{
    readonly TextBlock _title = Ui.Text(12, Ui.Sub);
    readonly TextBlock _pct = Ui.Text(36, null, true);
    readonly TextBlock _day = Ui.Text(13, Ui.Sub);
    readonly MeterRow _bar = new("", 0, false);
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(10) };
    static readonly CultureInfo Ru = new("ru-RU");

    public MonthProgressWidget(AppSettings settings) : base("month", settings, 250, 140)
    {
        _bar.Margin = new Thickness(0, 8, 0, 0);
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _title, _pct, _day, _bar }
        });

        _timer.Tick += (_, _) => Update();
        Closed += (_, _) => _timer.Stop();
        Update();
        _timer.Start();
    }

    void Update()
    {
        var now = DateTime.Now;
        int days = DateTime.DaysInMonth(now.Year, now.Month);
        double pct = ((now.Day - 1) + now.TimeOfDay.TotalHours / 24.0) / days * 100.0;
        _title.Text = "Прогресс месяца · " + now.ToString("MMMM", Ru);
        _pct.Text = Math.Round(pct) + "%";
        _day.Text = "День " + now.Day + " из " + days;
        _bar.Set(pct);
    }
}
