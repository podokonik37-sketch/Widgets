using System;
using System.Collections.Generic;

namespace Widgets;

public record WidgetInfo(string Id, string Title, string Description, Func<AppSettings, GlassWindow> Create);

// Знает, какие виджеты бывают, и показывает/убирает их.
public sealed class WidgetManager
{
    public static readonly WidgetInfo[] All =
    {
        new("clock", "Часы", "Время и дата", s => new ClockWidget(s)),
        new("player", "Плеер", "Что сейчас играет и управление", s => new PlayerWidget(s)),
        new("monitor", "Показатели ПК", "Процессор, память и диск", s => new SystemMonitorWidget(s)),
        new("month", "Прогресс месяца", "Сколько месяца уже прошло", s => new MonthProgressWidget(s)),
        new("notes", "Заметки", "Текст под рукой", s => new NotesWidget(s)),
        new("todo", "Задачи", "Список дел с галочками", s => new TodoWidget(s)),
        new("pomodoro", "Pomodoro", "Таймер для фокуса: 25 и 5 минут", s => new PomodoroWidget(s)),
        new("countdown", "Обратный отсчёт", "Сколько дней до события", s => new CountdownWidget(s)),
        new("uptime", "Время работы ПК", "Сколько компьютер включён", s => new UptimeWidget(s)),
        new("weather", "Погода", "Температура и прогноз на 3 дня", s => new WeatherWidget(s)),
        new("rates", "Курсы", "Доллар, евро, рубль и TON в BYN", s => new RatesWidget(s)),
        new("calendar", "Календарь", "Сегодняшнее число", s => new CalendarWidget(s)),
        new("photo", "Фото", "Подборка фото под выбранные цвета (бета)", s => new PhotoWidget(s)),
    };

    readonly AppSettings _s;
    readonly Dictionary<string, GlassWindow> _open = new();
    public event Action? Changed;

    public WidgetManager(AppSettings s)
    {
        _s = s;
        ApplyRefreshInterval();
    }

    // Передаёт настройки фона (частота кадров, размытие, режим скриншотов) в поток, который его считает.
    public void ApplyRefreshInterval()
    {
        Backdrop.Blur = _s.Blur;
        Backdrop.IntervalMs = _s.RefreshMs;
        Backdrop.Screenshots = _s.ShowInScreenshots;
    }

    // force = true обновляет даже при полноэкранной игре (нужно после смены настроек)
    public void RefreshAll(bool force)
    {
        Backdrop.Blur = _s.Blur;
        Backdrop.RequestAll(force);
    }

    public bool IsOpen(string id) => _open.ContainsKey(id);

    public void Show(WidgetInfo w)
    {
        if (_open.ContainsKey(w.Id)) return;
        var win = w.Create(_s);
        _s.Get(w.Id).Enabled = true;
        _s.Save();
        _open[w.Id] = win;
        Backdrop.Add(win);
        win.Closed += (_, _) => { Backdrop.Remove(win); _open.Remove(w.Id); Changed?.Invoke(); };
        win.Moved += x => Backdrop.Request(x);
        win.Show();
        Backdrop.Request(win);
        Changed?.Invoke();
    }

    public void Hide(string id)
    {
        if (!_open.TryGetValue(id, out var win)) return;
        _s.Get(id).Enabled = false;
        _s.Save();
        win.Close();
    }

    // При запуске возвращает те виджеты, что были включены. В первый раз включаются часы.
    public void Restore()
    {
        if (!_s.FirstRunDone)
        {
            _s.Get("clock").Enabled = true;
            _s.FirstRunDone = true;
            _s.Save();
        }
        foreach (var w in All)
            if (_s.Get(w.Id).Enabled) Show(w);
    }

    public void Restyle(string id) { if (_open.TryGetValue(id, out var win)) win.ApplyStyle(); }
    public void RestyleAll() { foreach (var win in _open.Values) win.ApplyStyle(); }
}
