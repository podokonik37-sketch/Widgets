using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Widgets;

// Общие элементы для виджетов: иконки-кнопки, "таблетки", поле ввода с подсказкой, перематываемая полоска.
static class Ctl
{
    public static readonly FontFamily Font = new("Segoe MDL2 Assets");
    public const string Prev = "\uE892", Next = "\uE893", Play = "\uE768", Pause = "\uE769", Music = "\uE8D6",
        Reset = "\uE72C", Unchecked = "\uE739", Checked = "\uE73A", Delete = "\uE711";

    public static TextBlock Glyph(string g, double size) => new()
    {
        Text = g,
        FontFamily = Font,
        FontSize = size,
        Foreground = Brushes.White,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    // Круглая кнопка с иконкой. Клик по ней не начинает перетаскивание окна.
    public static Border Button(string glyph, double size, bool filled, Action click, double box = 44, double margin = 6)
    {
        var b = new Border
        {
            Width = box,
            Height = box,
            CornerRadius = new CornerRadius(box / 2),
            Margin = new Thickness(margin, 0, margin, 0),
            Cursor = Cursors.Hand,
            Background = filled ? new SolidColorBrush(Color.FromArgb(0x38, 255, 255, 255)) : Brushes.Transparent,
            Child = Glyph(glyph, size)
        };
        b.MouseLeftButtonDown += (_, e) => e.Handled = true;
        b.MouseLeftButtonUp += (_, _) => click();
        return b;
    }

    // Кнопка-таблетка с текстом.
    public static Border Pill(string text, Action click)
    {
        var t = Ui.Text(13);
        t.Text = text;
        var b = new Border
        {
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = Cursors.Hand,
            Child = t
        };
        b.MouseLeftButtonDown += (_, e) => e.Handled = true;
        b.MouseLeftButtonUp += (_, _) => click();
        return b;
    }
}

// Поле ввода для стекла: прозрачное, с тонкой линией снизу и подсказкой, пока оно пустое.
sealed class HintBox : Border
{
    public readonly TextBox Box;

    public HintBox(string hint, bool multiline = false)
    {
        BorderBrush = Ui.Track;
        BorderThickness = new Thickness(0, 0, 0, multiline ? 0 : 1);

        Box = new TextBox
        {
            Background = Brushes.Transparent,
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            BorderThickness = new Thickness(0),
            FontSize = 13,
            Padding = new Thickness(0, 2, 0, 3),
            SelectionBrush = new SolidColorBrush(Color.FromArgb(0x90, 0x7C, 0x9C, 0xFF))
        };
        if (multiline)
        {
            Box.AcceptsReturn = true;
            Box.TextWrapping = TextWrapping.Wrap;
            Box.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        }

        var h = Ui.Text(13, Ui.Sub);
        h.Text = hint;
        h.IsHitTestVisible = false;
        h.Margin = new Thickness(2, 2, 0, 0);
        h.VerticalAlignment = VerticalAlignment.Top;

        var g = new Grid();
        g.Children.Add(Box);
        g.Children.Add(h);
        Box.TextChanged += (_, _) => h.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        Child = g;
    }
}

// Полоска прогресса, по которой можно кликнуть или потянуть, чтобы перемотать.
sealed class SeekBar : Grid
{
    readonly ColumnDefinition _fill = new() { Width = new GridLength(0.0001, GridUnitType.Star) };
    readonly ColumnDefinition _rest = new() { Width = new GridLength(1, GridUnitType.Star) };
    bool _drag;
    bool _seekable;

    public bool Dragging => _drag;
    public bool Seekable
    {
        get => _seekable;
        set { _seekable = value; Cursor = value ? Cursors.Hand : null; }
    }
    public event Action<double>? Scrub;   // доля 0..1, пока тянут
    public event Action<double>? Commit;  // доля 0..1, когда отпустили

    public SeekBar()
    {
        Height = 18;
        Background = Brushes.Transparent; // чтобы ловить клики по всей высоте
        var bar = new Grid { Height = 6, VerticalAlignment = VerticalAlignment.Center };
        bar.ColumnDefinitions.Add(_fill);
        bar.ColumnDefinitions.Add(_rest);
        var track = new Border { Background = Ui.Track, CornerRadius = new CornerRadius(3) };
        SetColumnSpan(track, 2);
        var fill = new Border { Background = Brushes.White, CornerRadius = new CornerRadius(3) };
        bar.Children.Add(track);
        bar.Children.Add(fill);
        Children.Add(bar);

        MouseLeftButtonDown += (_, e) =>
        {
            if (!_seekable) return; // если перематывать нельзя, окно можно тянуть за полоску
            e.Handled = true;
            _drag = true;
            CaptureMouse();
            Move(e);
        };
        MouseMove += (_, e) => { if (_drag) Move(e); };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!_drag) return;
            _drag = false;
            ReleaseMouseCapture();
            Commit?.Invoke(Frac(e));
        };
    }

    double Frac(MouseEventArgs e) => ActualWidth <= 0 ? 0 : Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1);

    void Move(MouseEventArgs e)
    {
        var f = Frac(e);
        SetFraction(f);
        Scrub?.Invoke(f);
    }

    public void SetFraction(double f)
    {
        f = Math.Clamp(f, 0, 1);
        _fill.Width = new GridLength(Math.Max(f, 0.0001), GridUnitType.Star);
        _rest.Width = new GridLength(Math.Max(1 - f, 0.0001), GridUnitType.Star);
    }
}
