using System;
using System.Globalization;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Widgets;

// Погода от Open-Meteo (бесплатно, без ключей). Город определяется по IP, его можно поменять прямо в виджете.
// Последние данные сохраняются: без сети виджет показывает их с пометкой, а не пустоту.
public sealed class WeatherWidget : GlassWindow
{
    static readonly CultureInfo Ru = new("ru-RU");
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static readonly FontFamily Sym = new("Segoe UI Symbol");

    readonly HintBox _city = new("Город");
    readonly TextBlock _temp = Ui.Text(40, null, true);
    readonly TextBlock _icon = new() { FontFamily = Sym, FontSize = 38, Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _desc = Ui.Text(13);
    readonly TextBlock _feels = Ui.Text(12, Ui.Sub);
    readonly TextBlock _status = Ui.Text(11, Ui.Sub);
    readonly Grid _days = new();
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(20) };
    double _lat, _lon;
    string _name = "";
    DateTime _updated;
    bool _stale;

    public WeatherWidget(AppSettings settings) : base("weather", settings, 330, 225)
    {
        _name = GetData("name");
        double.TryParse(GetData("lat"), NumberStyles.Float, Inv, out _lat);
        double.TryParse(GetData("lon"), NumberStyles.Float, Inv, out _lon);
        _city.Box.Text = _name;
        _city.HorizontalAlignment = HorizontalAlignment.Left;
        _city.Width = 170;

        for (int i = 0; i < 3; i++) _days.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        _days.Margin = new Thickness(0, 8, 0, 4);

        var mid = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
            Children = { _desc, _feels }
        };
        var now = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        now.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        now.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        now.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(mid, 1);
        Grid.SetColumn(_icon, 2);
        now.Children.Add(_temp);
        now.Children.Add(mid);
        now.Children.Add(_icon);

        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { _city, now, _days, _status }
        });

        _city.Box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Keyboard.ClearFocus(); };
        _city.Box.LostKeyboardFocus += (_, _) => OnCityEdited();

        // сначала показываем сохранённые данные, потом обновляем
        var cache = GetData("cache");
        if (cache.Length > 0)
        {
            try
            {
                using var doc = JsonDocument.Parse(cache);
                _updated = DateTime.TryParse(GetData("cacheAt"), null, DateTimeStyles.RoundtripKind, out var at) ? at : DateTime.Now;
                Render(doc.RootElement);
                _stale = true;
                UpdateStatus();
            }
            catch { }
        }
        else _status.Text = "загружаю…";

        _timer.Tick += (_, _) => Refresh();
        Closed += (_, _) => _timer.Stop();
        _timer.Start();
        Refresh();
    }

    async void Refresh()
    {
        try
        {
            if (_lat == 0 && _lon == 0) await Locate();
            await Load();
            _stale = false;
        }
        catch (Exception e)
        {
            Log.Once("погода: " + e.Message);
            _stale = true;
        }
        UpdateStatus();
    }

    void UpdateStatus()
    {
        _status.Text = _updated == default ? "нет связи"
            : (_stale ? "нет связи, данные от " : "обновлено в ") + _updated.ToString("HH:mm", Ru);
    }

    void SetPlace(string name, double lat, double lon)
    {
        _name = name;
        _lat = lat;
        _lon = lon;
        _city.Box.Text = name;
        SetData("name", name);
        SetData("lat", lat.ToString(Inv));
        SetData("lon", lon.ToString(Inv));
    }

    // Город по IP-адресу. Если не вышло, берём Минск: его можно поменять в виджете.
    async Task Locate()
    {
        try
        {
            using var doc = await Net.GetJson("https://ipwho.is/");
            var r = doc.RootElement;
            if (r.GetProperty("success").GetBoolean())
            {
                SetPlace(r.GetProperty("city").GetString() ?? "", r.GetProperty("latitude").GetDouble(), r.GetProperty("longitude").GetDouble());
                return;
            }
        }
        catch (Exception e) { Log.Once("погода: не удалось определить город по IP: " + e.Message); }
        SetPlace("Минск", 53.9, 27.5667);
    }

    async void OnCityEdited()
    {
        var text = _city.Box.Text.Trim();
        if (text.Length == 0 || text == _name) { _city.Box.Text = _name; return; }
        try
        {
            using var doc = await Net.GetJson("https://geocoding-api.open-meteo.com/v1/search?count=1&language=ru&name=" + Uri.EscapeDataString(text));
            if (doc.RootElement.TryGetProperty("results", out var res) && res.GetArrayLength() > 0)
            {
                var p = res[0];
                SetPlace(p.GetProperty("name").GetString() ?? text, p.GetProperty("latitude").GetDouble(), p.GetProperty("longitude").GetDouble());
                Refresh();
                return;
            }
            _status.Text = "город не найден";
        }
        catch (Exception e)
        {
            Log.Once("погода: поиск города: " + e.Message);
            _status.Text = "нет связи";
        }
        _city.Box.Text = _name;
    }

    async Task Load()
    {
        string url = "https://api.open-meteo.com/v1/forecast?latitude=" + _lat.ToString(Inv) + "&longitude=" + _lon.ToString(Inv)
            + "&current=temperature_2m,apparent_temperature,weather_code,is_day"
            + "&daily=weather_code,temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=4";
        using var doc = await Net.GetJson(url);
        _updated = DateTime.Now;
        SetData("cache", doc.RootElement.GetRawText());
        SetData("cacheAt", _updated.ToString("o"));
        Render(doc.RootElement);
    }

    static string Deg(double v) => ((int)Math.Round(v)).ToString(Inv) + "°";

    void Render(JsonElement root)
    {
        var cur = root.GetProperty("current");
        var (glyph, text) = Describe(cur.GetProperty("weather_code").GetInt32(), cur.GetProperty("is_day").GetInt32() == 1);
        _temp.Text = Deg(cur.GetProperty("temperature_2m").GetDouble());
        _icon.Text = glyph;
        _desc.Text = text;
        _feels.Text = "ощущается как " + Deg(cur.GetProperty("apparent_temperature").GetDouble());

        var daily = root.GetProperty("daily");
        _days.Children.Clear();
        for (int i = 1; i <= 3; i++)
        {
            var date = DateTime.ParseExact(daily.GetProperty("time")[i].GetString()!, "yyyy-MM-dd", Inv);
            var (g, _) = Describe(daily.GetProperty("weather_code")[i].GetInt32(), true);
            var name = Ui.Text(11, Ui.Sub);
            name.Text = date.ToString("ddd", Ru);
            var icon = new TextBlock { Text = g, FontFamily = Sym, FontSize = 18, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center };
            var range = Ui.Text(12);
            range.Text = Deg(daily.GetProperty("temperature_2m_min")[i].GetDouble()) + " … " + Deg(daily.GetProperty("temperature_2m_max")[i].GetDouble());
            name.HorizontalAlignment = HorizontalAlignment.Center;
            range.HorizontalAlignment = HorizontalAlignment.Center;
            var cell = new StackPanel { Children = { name, icon, range } };
            Grid.SetColumn(cell, i - 1);
            _days.Children.Add(cell);
        }
    }

    // Коды погоды WMO (их отдаёт Open-Meteo) в значок и русский текст.
    static (string Glyph, string Text) Describe(int code, bool day) => code switch
    {
        0 => (day ? "\u2600" : "\u263E", "Ясно"),
        1 => (day ? "\u2600" : "\u263E", "Почти ясно"),
        2 => ("\u26C5", "Переменная облачность"),
        3 => ("\u2601", "Пасмурно"),
        45 or 48 => ("\u2601", "Туман"),
        >= 51 and <= 57 => ("\u2602", "Морось"),
        >= 61 and <= 67 => ("\u2602", "Дождь"),
        >= 71 and <= 77 => ("\u2744", "Снег"),
        >= 80 and <= 82 => ("\u2602", "Ливень"),
        85 or 86 => ("\u2744", "Снегопад"),
        >= 95 => ("\u26A1", "Гроза"),
        _ => ("\u2601", "Облачно"),
    };
}
