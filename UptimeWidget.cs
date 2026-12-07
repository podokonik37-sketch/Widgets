using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Widgets;

public sealed class UptimeWidget : GlassWindow
{
    static readonly CultureInfo Ru = new("ru-RU");
    readonly TextBlock _value = Ui.Text(30, null, true);
    readonly TextBlock _since = Ui.Text(12, Ui.Sub);
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(60) };

    public UptimeWidget(AppSettings settings) : base("uptime", settings, 250, 120)
    {
        var title = Ui.Text(12, Ui.Sub);
        title.Text = "Компьютер работает";
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title, _value, _since }
        });

        _timer.Tick += (_, _) => Update();
        Closed += (_, _) => _timer.Stop();
        Update();
        _timer.Start();
    }

    void Update()
    {
        var up = TimeSpan.FromMilliseconds(Environment.TickCount64);
        _value.Text = up.TotalDays >= 1 ? $"{(int)up.TotalDays} д {up.Hours} ч"
                    : up.TotalHours >= 1 ? $"{up.Hours} ч {up.Minutes} мин"
                    : $"{up.Minutes} мин";
        _since.Text = "включён " + (DateTime.Now - up).ToString("d MMM, HH:mm", Ru);
    }
}
