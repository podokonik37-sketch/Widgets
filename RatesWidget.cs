using System;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Widgets;

// Курсы к белорусскому рублю: официальные курсы Нацбанка РБ и TON с CoinGecko (оба бесплатно, без ключей).
// Последние данные сохраняются и показываются, если сети нет.
public sealed class RatesWidget : GlassWindow
{
    public class RatesData
    {
        public DateTime At { get; set; }
        public double Usd { get; set; }
        public double Eur { get; set; }
        public double Rub100 { get; set; }
        public double? TonUsd { get; set; }
        public double? TonChange { get; set; }
    }

    static readonly CultureInfo Ru = new("ru-RU");
    readonly StackPanel _rows = new();
    readonly TextBlock _status = Ui.Text(11, Ui.Sub);
    readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMinutes(30) };
    RatesData? _data;
    bool _stale;

    public RatesWidget(AppSettings settings) : base("rates", settings, 270, 225)
    {
        var title = Ui.Text(15, null, true);
        title.Text = "Курсы к BYN";
        _status.Margin = new Thickness(0, 8, 0, 0);
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title, _rows, _status }
        });

        try { _data = JsonSerializer.Deserialize<RatesData>(GetData("cache", "null")); } catch { }
        if (_data != null) { _stale = true; Render(); UpdateStatus(); }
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
            double usd = 0, eur = 0, rub100 = 0;
            using (var doc = await Net.GetJson("https://api.nbrb.by/exrates/rates?periodicity=0"))
            {
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    var abbr = el.GetProperty("Cur_Abbreviation").GetString();
                    int scale = el.GetProperty("Cur_Scale").GetInt32();
                    double rate = el.GetProperty("Cur_OfficialRate").GetDouble();
                    switch (abbr)
                    {
                        case "USD": usd = rate / scale; break;
                        case "EUR": eur = rate / scale; break;
                        case "RUB": rub100 = rate / scale * 100; break;
                    }
                }
            }
            if (usd <= 0) throw new Exception("Нацбанк не вернул курс доллара");

            var d = new RatesData { At = DateTime.Now, Usd = usd, Eur = eur, Rub100 = rub100, TonUsd = _data?.TonUsd, TonChange = _data?.TonChange };
            try
            {
                using var cg = await Net.GetJson("https://api.coingecko.com/api/v3/simple/price?ids=the-open-network&vs_currencies=usd&include_24hr_change=true");
                var t = cg.RootElement.GetProperty("the-open-network");
                d.TonUsd = t.GetProperty("usd").GetDouble();
                if (t.TryGetProperty("usd_24h_change", out var ch)) d.TonChange = ch.GetDouble();
            }
            catch (Exception e) { Log.Once("курсы: TON: " + e.Message); }

            _data = d;
            _stale = false;
            SetData("cache", JsonSerializer.Serialize(d));
            Render();
        }
        catch (Exception e)
        {
            Log.Once("курсы: " + e.Message);
            _stale = true;
        }
        UpdateStatus();
    }

    void UpdateStatus()
    {
        _status.Text = _data == null ? "нет связи"
            : (_stale ? "нет связи, данные от " : "обновлено в ") + _data.At.ToString("HH:mm", Ru);
    }

    void Render()
    {
        _rows.Children.Clear();
        if (_data == null) return;
        AddRow("$  Доллар", _data.Usd.ToString("0.0000", Ru), null);
        AddRow("€  Евро", _data.Eur.ToString("0.0000", Ru), null);
        AddRow("₽  100 рублей", _data.Rub100.ToString("0.0000", Ru), null);
        if (_data.TonUsd != null)
        {
            string? delta = null;
            bool up = true;
            if (_data.TonChange != null)
            {
                up = _data.TonChange >= 0;
                delta = (up ? "▲ " : "▼ ") + Math.Abs(_data.TonChange.Value).ToString("0.0", Ru) + "%";
            }
            AddRow("TON", (_data.TonUsd.Value * _data.Usd).ToString("0.00", Ru), delta, up);
        }
    }

    void AddRow(string label, string value, string? delta, bool up = true)
    {
        var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });

        var l = Ui.Text(14, Ui.Sub);
        l.Text = label;
        var v = Ui.Text(15, null, true);
        v.Text = value;
        v.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(v, 1);
        row.Children.Add(l);
        row.Children.Add(v);

        if (delta != null)
        {
            var dl = Ui.Text(12, new SolidColorBrush(up ? Color.FromRgb(0x5D, 0xDB, 0xB0) : Color.FromRgb(0xFF, 0x8F, 0xAB)));
            dl.Text = delta;
            dl.HorizontalAlignment = HorizontalAlignment.Right;
            dl.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(dl, 2);
            row.Children.Add(dl);
        }
        _rows.Children.Add(row);
    }
}
