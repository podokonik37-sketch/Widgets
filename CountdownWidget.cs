using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Widgets;

public sealed class CountdownWidget : GlassWindow
{
    static readonly CultureInfo Ru = new("ru-RU");
    readonly HintBox _name = new("Название события");
    readonly HintBox _date = new("дд.мм.гггг");
    readonly TextBlock _days = Ui.Text(40, null, true);
    readonly TextBlock _sub = Ui.Text(12, Ui.Sub);
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(30) };
    DateTime _target;

    public CountdownWidget(AppSettings settings) : base("countdown", settings, 270, 205)
    {
        _name.Box.Text = GetData("name", "Новый год");
        if (!DateTime.TryParseExact(GetData("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _target))
            _target = new DateTime(DateTime.Today.Year + 1, 1, 1);
        _date.Box.Text = _target.ToString("dd.MM.yyyy", Ru);

        _name.Margin = new Thickness(0, 0, 0, 6);
        _date.Width = 110;
        var label = Ui.Text(12, Ui.Sub);
        label.Text = "Дата: ";
        label.VerticalAlignment = VerticalAlignment.Center;
        var dateRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), Children = { label, _date } };

        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _name, _days, _sub, dateRow }
        });

        _name.Box.LostKeyboardFocus += (_, _) => SetData("name", _name.Box.Text);
        _date.Box.LostKeyboardFocus += (_, _) => CommitDate();
        _name.Box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Keyboard.ClearFocus(); };
        _date.Box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Keyboard.ClearFocus(); };

        _timer.Tick += (_, _) => Update();
        Closed += (_, _) => _timer.Stop();
        _timer.Start();
        Update();
    }

    void CommitDate()
    {
        if (DateTime.TryParse(_date.Box.Text, Ru, DateTimeStyles.None, out var d))
        {
            _target = d.Date;
            SetData("date", _target.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        }
        _date.Box.Text = _target.ToString("dd.MM.yyyy", Ru); // если ввели непонятное, возвращаем прежнюю дату
        Update();
    }

    void Update()
    {
        int d = (_target.Date - DateTime.Today).Days;
        _days.Text = d > 0 ? d + " дн." : d == 0 ? "Сегодня!" : "Прошло " + (-d) + " дн.";
        _sub.Text = (d > 0 ? "до " : "") + _target.ToString("d MMMM yyyy", Ru);
    }
}
