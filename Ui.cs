using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Widgets;

static class Ui
{
    static SolidColorBrush White(byte a)
    {
        var b = new SolidColorBrush(Color.FromArgb(a, 255, 255, 255));
        b.Freeze();
        return b;
    }

    public static readonly Brush Sub = White(0xCC);
    public static readonly Brush Edge = White(0x70);
    public static readonly Brush Track = White(0x40);

    public static TextBlock Text(double size, Brush? fg = null, bool medium = false) => new TextBlock
    {
        FontSize = size,
        Foreground = fg ?? Brushes.White,
        FontWeight = medium ? FontWeights.Medium : FontWeights.Normal
    };

    // Отступы внутри виджета (рамку и стекло рисует GlassWindow).
    public static Border Card(UIElement child) => new Border
    {
        Padding = new Thickness(18, 14, 18, 14),
        Child = child
    };
}

// Строка "подпись + полоска + процент".
sealed class MeterRow : Grid
{
    readonly ColumnDefinition _fill = new() { Width = new GridLength(1, GridUnitType.Star) };
    readonly ColumnDefinition _rest = new() { Width = new GridLength(99, GridUnitType.Star) };
    readonly TextBlock _val = Ui.Text(13);

    public MeterRow(string label, double labelWidth = 50, bool showValue = true)
    {
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(showValue ? 44 : 0) });

        var lab = Ui.Text(13, Ui.Sub);
        lab.Text = label;
        lab.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(lab, 0);
        Children.Add(lab);

        var bar = new Grid { Height = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        bar.ColumnDefinitions.Add(_fill);
        bar.ColumnDefinitions.Add(_rest);
        var track = new Border { Background = Ui.Track, CornerRadius = new CornerRadius(3) };
        SetColumnSpan(track, 2);
        var fill = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(3) };
        SetColumn(fill, 0);
        bar.Children.Add(track);
        bar.Children.Add(fill);
        SetColumn(bar, 1);
        Children.Add(bar);

        _val.HorizontalAlignment = HorizontalAlignment.Right;
        _val.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(_val, 2);
        Children.Add(_val);
    }

    public void Set(double pct)
    {
        double p = Math.Clamp(pct, 0, 100);
        _fill.Width = new GridLength(Math.Max(p, 0.01), GridUnitType.Star);
        _rest.Width = new GridLength(Math.Max(100 - p, 0.01), GridUnitType.Star);
        _val.Text = Math.Round(p) + "%";
    }
}
