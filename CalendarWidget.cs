using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Widgets;

// Просто сегодняшнее число: крупно число, ниже день недели и месяц.
public sealed class CalendarWidget : GlassWindow
{
    static readonly CultureInfo Ru = new("ru-RU");
    readonly TextBlock _day = Ui.Text(54, null, true);
    readonly TextBlock _week = Ui.Text(15);
    readonly TextBlock _month = Ui.Text(12, Ui.Sub);
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(1) };
    int _shown = -1;

    public CalendarWidget(AppSettings settings) : base("calendar", settings, 210, 160)
    {
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _day, _week, _month }
        });
        _timer.Tick += (_, _) => Update();
        Closed += (_, _) => _timer.Stop();
        Update();
        _timer.Start();
    }

    void Update()
    {
        var n = DateTime.Now;
        if (n.DayOfYear + n.Year * 400 == _shown) return; // дата не менялась
        _shown = n.DayOfYear + n.Year * 400;
        _day.Text = n.Day.ToString(Ru);
        var w = n.ToString("dddd", Ru);
        _week.Text = char.ToUpper(w[0], Ru) + w.Substring(1);
        _month.Text = n.ToString("MMMM yyyy", Ru);
    }
}
