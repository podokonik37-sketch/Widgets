using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Widgets;

// Переключатель в стиле современных настроек: бегунок плавно переезжает, включённый светится акцентным цветом.
sealed class SwitchControl : Border
{
    static SolidColorBrush Fz(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static readonly Brush OffBrush = Fz(Color.FromArgb(0x45, 255, 255, 255));
    static readonly Brush OnBrush = Fz(Color.FromRgb(0x7C, 0x9C, 0xFF));

    readonly Border _knob;
    bool _on;

    public event Action<bool>? Toggled;   // вызывается только когда человек нажал сам

    public SwitchControl(bool on)
    {
        Width = 46;
        Height = 26;
        CornerRadius = new CornerRadius(13);
        Cursor = Cursors.Hand;
        VerticalAlignment = VerticalAlignment.Center;
        _knob = new Border
        {
            Width = 20,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        Child = _knob;
        Set(on, false);
        MouseLeftButtonUp += (_, _) => { Set(!_on, true); Toggled?.Invoke(_on); };
    }

    public void Set(bool on, bool animate)
    {
        _on = on;
        Background = on ? OnBrush : OffBrush;
        var target = new Thickness(on ? 23 : 3, 0, 0, 0);
        if (animate)
            _knob.BeginAnimation(FrameworkElement.MarginProperty, new ThicknessAnimation(target, TimeSpan.FromMilliseconds(130)));
        else
        {
            _knob.BeginAnimation(FrameworkElement.MarginProperty, null);
            _knob.Margin = target;
        }
    }
}

// Окно каталога: две вкладки, "Виджеты" (включить и покрасить) и "Оформление" (общий стиль стекла).
public sealed class CatalogWindow : Window
{
    static CatalogWindow? _inst;

    public static void ShowSingle(AppSettings s, WidgetManager m)
    {
        if (_inst == null) { _inst = new CatalogWindow(s, m); _inst.Show(); }
        else
        {
            if (_inst.WindowState == WindowState.Minimized) _inst.WindowState = WindowState.Normal;
            _inst.Activate();
        }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    static readonly string[] Swatches = { "#7C9CFF", "#5DDBB0", "#FF8FAB", "#FFC15E", "#B28CFF", "#FF7A59" };

    static SolidColorBrush Br(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    static readonly Brush BgWin = Br(Color.FromRgb(0x12, 0x14, 0x1D));
    static readonly Brush CardBg = Br(Color.FromRgb(0x1B, 0x1E, 0x2B));
    static readonly Brush CardEdge = Br(Color.FromArgb(0x22, 255, 255, 255));
    static readonly Brush Muted = Br(Color.FromRgb(0x9A, 0xA1, 0xB9));
    static readonly Brush Active = Br(Color.FromRgb(0x2B, 0x30, 0x47));
    static readonly Brush ChipOff = Br(Color.FromArgb(0x1E, 255, 255, 255));
    static readonly Brush ChipOn = Br(Color.FromRgb(0x7C, 0x9C, 0xFF));
    static readonly Brush ChipOnText = Br(Color.FromRgb(0x12, 0x14, 0x1D));

    // Современный вид ползунка и полосы прокрутки вместо стандартных из Windows 95.
    const string StylesXaml = """
<ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                    xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Style TargetType="Slider">
    <Setter Property="Height" Value="24"/>
    <Setter Property="Focusable" Value="True"/>
    <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="Slider">
          <Grid Background="Transparent">
            <Border Height="4" CornerRadius="2" Background="#33FFFFFF" VerticalAlignment="Center"/>
            <Track x:Name="PART_Track">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command="Slider.DecreaseLarge" Focusable="False">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType="RepeatButton">
                      <Border Height="4" CornerRadius="2" Background="#7C9CFF" VerticalAlignment="Center"/>
                    </ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command="Slider.IncreaseLarge" Focusable="False">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType="RepeatButton">
                      <Border Height="24" Background="Transparent"/>
                    </ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb Width="20" Height="20" Focusable="False">
                  <Thumb.Template>
                    <ControlTemplate TargetType="Thumb">
                      <Border Width="20" Height="20" CornerRadius="10" Background="White"/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType="ScrollBar">
    <Setter Property="Background" Value="Transparent"/>
    <Setter Property="Width" Value="10"/>
    <Setter Property="MinWidth" Value="10"/>
    <Setter Property="Template">
      <Setter.Value>
        <ControlTemplate TargetType="ScrollBar">
          <Grid Background="Transparent">
            <Track x:Name="PART_Track" IsDirectionReversed="True">
              <Track.DecreaseRepeatButton>
                <RepeatButton Command="ScrollBar.PageUpCommand" Focusable="False">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.DecreaseRepeatButton>
              <Track.IncreaseRepeatButton>
                <RepeatButton Command="ScrollBar.PageDownCommand" Focusable="False">
                  <RepeatButton.Template>
                    <ControlTemplate TargetType="RepeatButton"><Border Background="Transparent"/></ControlTemplate>
                  </RepeatButton.Template>
                </RepeatButton>
              </Track.IncreaseRepeatButton>
              <Track.Thumb>
                <Thumb Focusable="False">
                  <Thumb.Template>
                    <ControlTemplate TargetType="Thumb">
                      <Border CornerRadius="4" Background="#55FFFFFF" Margin="2,0"/>
                    </ControlTemplate>
                  </Thumb.Template>
                </Thumb>
              </Track.Thumb>
            </Track>
          </Grid>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>
""";

    static TextBlock T(string text, double size, Brush? fg = null, bool medium = false)
    {
        var t = Ui.Text(size, fg, medium);
        t.Text = text;
        return t;
    }

    static Border Card(UIElement child, double bottom = 10) => new Border
    {
        Background = CardBg,
        BorderBrush = CardEdge,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(16),
        Padding = new Thickness(16),
        Margin = new Thickness(0, 0, 0, bottom),
        Child = child
    };

    // Ряд кнопок-вариантов, выбранная подсвечена.
    static WrapPanel ChipGroup(string[] names, int selected, Action<int> pick)
    {
        var panel = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        var chips = new List<Border>();
        void Mark(int sel)
        {
            for (int k = 0; k < chips.Count; k++)
            {
                chips[k].Background = k == sel ? ChipOn : ChipOff;
                ((TextBlock)chips[k].Child).Foreground = k == sel ? ChipOnText : Brushes.White;
            }
        }
        for (int i = 0; i < names.Length; i++)
        {
            int idx = i;
            var chip = new Border
            {
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = Cursors.Hand,
                Child = T(names[i], 13, Brushes.White, true)
            };
            chip.MouseLeftButtonUp += (_, _) => { Mark(idx); pick(idx); };
            chips.Add(chip);
            panel.Children.Add(chip);
        }
        Mark(selected);
        return panel;
    }

    // Подпись над элементом настройки.
    static UIElement Labeled(string label, UIElement content)
    {
        var p = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
        p.Children.Add(T(label, 12, Muted));
        p.Children.Add(content);
        return p;
    }

    // Строка "заголовок и пояснение слева, переключатель справа".
    static UIElement SwitchRow(string title, string? desc, bool on, Action<bool> changed)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        texts.Children.Add(T(title, 15, null, true));
        if (desc != null)
        {
            var d = T(desc, 12, Muted);
            d.TextWrapping = TextWrapping.Wrap;
            d.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(d);
        }
        var sw = new SwitchControl(on);
        sw.Toggled += changed;
        Grid.SetColumn(sw, 1);
        g.Children.Add(texts);
        g.Children.Add(sw);
        return g;
    }

    // Подпись, значение справа и ползунок на всю ширину.
    static UIElement SliderRow(string label, double min, double max, double val, double step, Func<double, string> fmt, Action<double> changed, Action completed)
    {
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var value = T(fmt(val), 14, Muted);
        Grid.SetColumn(value, 1);
        head.Children.Add(T(label, 15, null, true));
        head.Children.Add(value);

        var sl = new Slider { Minimum = min, Maximum = max, Value = val, Margin = new Thickness(0, 8, 0, 0) };
        if (step > 0) { sl.IsSnapToTickEnabled = true; sl.TickFrequency = step; }
        sl.ValueChanged += (_, _) => { value.Text = fmt(sl.Value); changed(sl.Value); };
        sl.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => completed()));

        var p = new StackPanel();
        p.Children.Add(head);
        p.Children.Add(sl);
        return p;
    }

    CatalogWindow(AppSettings s, WidgetManager m)
    {
        Title = "Каталог виджетов";
        Width = 560;
        Height = 720;
        MinWidth = 440;
        MinHeight = 480;
        Background = BgWin;
        Foreground = Brushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;

        try { Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(StylesXaml)); }
        catch (Exception ex) { Log.Once("Не удалось применить стиль каталога: " + ex.Message); }

        // Тёмная рамка окна под цвет фона (на старых Windows просто не сработает).
        SourceInitialized += (_, _) =>
        {
            try
            {
                var h = new WindowInteropHelper(this).Handle;
                int on = 1, cap = 0x001D1412, txt = 0x00FFFFFF;
                DwmSetWindowAttribute(h, 20, ref on, 4);
                DwmSetWindowAttribute(h, 19, ref on, 4);
                DwmSetWindowAttribute(h, 35, ref cap, 4);
                DwmSetWindowAttribute(h, 36, ref txt, 4);
            }
            catch { }
        };

        var refreshers = new List<Action>();

        // ---- шапка и вкладки ----
        var header = new StackPanel { Margin = new Thickness(24, 20, 24, 0) };
        header.Children.Add(T("Виджеты", 28, null, true));
        var sub = T("Включай нужные и настраивай стекло под себя.", 13, Muted);
        sub.Margin = new Thickness(0, 2, 0, 0);
        header.Children.Add(sub);

        Border Tab(string text)
        {
            var t = T(text, 14, Muted, true);
            t.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(0, 8, 0, 8), Cursor = Cursors.Hand, Child = t };
        }
        var tabW = Tab("Виджеты");
        var tabL = Tab("Оформление");
        var tabGrid = new Grid();
        tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tabGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(tabL, 1);
        tabGrid.Children.Add(tabW);
        tabGrid.Children.Add(tabL);
        var tabBar = new Border
        {
            Background = CardBg,
            CornerRadius = new CornerRadius(13),
            Padding = new Thickness(3),
            Margin = new Thickness(24, 16, 24, 14),
            Child = tabGrid
        };

        var pageWidgets = new StackPanel();
        var pageLook = new StackPanel { Visibility = Visibility.Collapsed };

        void Select(bool widgets)
        {
            pageWidgets.Visibility = widgets ? Visibility.Visible : Visibility.Collapsed;
            pageLook.Visibility = widgets ? Visibility.Collapsed : Visibility.Visible;
            tabW.Background = widgets ? Active : Brushes.Transparent;
            tabL.Background = widgets ? Brushes.Transparent : Active;
            ((TextBlock)tabW.Child).Foreground = widgets ? Brushes.White : Muted;
            ((TextBlock)tabL.Child).Foreground = widgets ? Muted : Brushes.White;
        }
        tabW.MouseLeftButtonUp += (_, _) => Select(true);
        tabL.MouseLeftButtonUp += (_, _) => Select(false);
        Select(true);

        // ---- вкладка "Виджеты" ----
        // поиск и счётчик включённых
        var searchText = new TextBox
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = Brushes.White,
            CaretBrush = Brushes.White,
            FontSize = 14,
            Padding = new Thickness(0),
            VerticalContentAlignment = VerticalAlignment.Center
        };
        var placeholder = T("Поиск виджетов", 14, Muted);
        placeholder.IsHitTestVisible = false;
        placeholder.VerticalAlignment = VerticalAlignment.Center;
        var searchGrid = new Grid();
        searchGrid.Children.Add(searchText);
        searchGrid.Children.Add(placeholder);
        var searchBox = new Border
        {
            Background = CardBg,
            BorderBrush = CardEdge,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 9, 14, 9),
            Child = searchGrid
        };
        var count = T("", 12, Muted);
        count.VerticalAlignment = VerticalAlignment.Center;
        count.Margin = new Thickness(14, 0, 2, 0);
        var searchRow = new Grid { Margin = new Thickness(0, 0, 0, 12) };
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(count, 1);
        searchRow.Children.Add(searchBox);
        searchRow.Children.Add(count);
        pageWidgets.Children.Add(searchRow);

        // дополнительные настройки плеера: как выглядит текст песни
        UIElement PlayerOptions(WidgetConfig cfg)
        {
            void Save(string key, string val)
            {
                cfg.Data[key] = val;
                m.Restyle("player");
                s.Save();
            }
            string Get(string key, string def) => cfg.Data.TryGetValue(key, out var v) ? v : def;

            var box = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            box.Children.Add(T("Текст песни", 14, null, true));

            int size = int.TryParse(Get("ly_size", "1"), out var sz) ? Math.Clamp(sz, 0, 2) : 1;
            box.Children.Add(Labeled("Размер", ChipGroup(new[] { "Мелкий", "Обычный", "Крупный" }, size,
                i => Save("ly_size", i.ToString()))));

            var anims = new[] { "slide", "fade", "none" };
            int ai = Math.Max(0, Array.IndexOf(anims, Get("ly_anim", "slide")));
            box.Children.Add(Labeled("Анимация смены строки", ChipGroup(new[] { "Плавная", "Появление", "Нет" }, ai,
                i => Save("ly_anim", anims[i]))));

            // цвет текущей строки: белый или один из акцентных
            var colorRow = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var rings = new List<(Border Ring, string Hex)>();
            void MarkColor()
            {
                var curHex = Get("ly_color", "");
                foreach (var r in rings)
                    r.Ring.BorderBrush = string.Equals(r.Hex, curHex, StringComparison.OrdinalIgnoreCase) ? ChipOn : Brushes.Transparent;
            }
            foreach (var hex in new[] { "" }.Concat(Swatches))
            {
                var col = hex == "" ? Colors.White : (Color)ColorConverter.ConvertFromString(hex);
                var ring = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    BorderThickness = new Thickness(2),
                    BorderBrush = Brushes.Transparent,
                    Margin = new Thickness(0, 0, 8, 8),
                    Padding = new Thickness(2),
                    Cursor = Cursors.Hand,
                    ToolTip = hex == "" ? "Белый" : hex,
                    Child = new Border { CornerRadius = new CornerRadius(11), Background = Br(col) }
                };
                var hx = hex;
                ring.MouseLeftButtonUp += (_, _) => { Save("ly_color", hx); MarkColor(); };
                rings.Add((ring, hex));
                colorRow.Children.Add(ring);
            }
            MarkColor();
            box.Children.Add(Labeled("Цвет текущей строки", colorRow));

            double shift = double.TryParse(Get("ly_shift", "0"), NumberStyles.Float, CultureInfo.InvariantCulture, out var sh) ? sh : 0;
            var shiftRow = SliderRow("Сдвиг по времени (если текст спешит или отстаёт)", -2, 2, shift, 0.1,
                v => v.ToString("+0.0;-0.0;0.0") + " с",
                v => { cfg.Data["ly_shift"] = v.ToString(CultureInfo.InvariantCulture); m.Restyle("player"); },
                () => s.Save());
            box.Children.Add(new Border { Margin = new Thickness(0, 6, 0, 0), Child = shiftRow });
            return box;
        }

        // дополнительные настройки виджета "Фото": как часто менять фото
        UIElement PhotoOptions(WidgetConfig cfg)
        {
            var values = new[] { 0, 15, 30, 60, 300 };
            int cur = int.TryParse(cfg.Data.TryGetValue("photo_every", out var v) ? v : "60", out var sec) ? sec : 60;
            int ci = Math.Max(0, Array.IndexOf(values, cur));
            var box = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
            box.Children.Add(T("Фото", 14, null, true));
            box.Children.Add(Labeled("Менять фото (если их несколько)", ChipGroup(
                new[] { "Не менять", "15 с", "30 с", "1 мин", "5 мин" }, ci,
                i =>
                {
                    cfg.Data["photo_every"] = values[i].ToString();
                    m.Restyle("photo");
                    s.Save();
                })));
            return box;
        }

        var cards = new List<(Border Card, string Text)>();
        int total = 0;

        int n = 0;
        foreach (var w in WidgetManager.All)
        {
            var info = w;
            var cfg = s.Get(info.Id);
            var accent = (Color)ColorConverter.ConvertFromString(Swatches[n++ % Swatches.Length]);

            var badge = new Border
            {
                Width = 44,
                Height = 44,
                CornerRadius = new CornerRadius(13),
                Background = Br(Color.FromArgb(0x33, accent.R, accent.G, accent.B)),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = info.Title.Substring(0, 1).ToUpperInvariant(),
                    FontSize = 19,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Br(accent),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center
                }
            };

            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 10, 0) };
            texts.Children.Add(T(info.Title, 15, null, true));
            var desc = T(info.Description, 12, Muted);
            desc.TextWrapping = TextWrapping.Wrap;
            desc.Margin = new Thickness(0, 2, 0, 0);
            texts.Children.Add(desc);

            // чип "Цвет": точка текущего цвета, по нажатию раскрывает настройки
            var dot = new Border { Width = 12, Height = 12, CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            var chipRow = new StackPanel { Orientation = Orientation.Horizontal };
            chipRow.Children.Add(dot);
            chipRow.Children.Add(T("Настроить", 12, Brushes.White, true));
            var colorChip = new Border
            {
                Background = ChipOff,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(10, 5, 10, 5),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = chipRow
            };

            var sw = new SwitchControl(m.IsOpen(info.Id));
            sw.Toggled += on => { if (on) m.Show(info); else m.Hide(info.Id); };
            refreshers.Add(() => sw.Set(m.IsOpen(info.Id), true));

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(texts, 1);
            Grid.SetColumn(colorChip, 2);
            Grid.SetColumn(sw, 3);
            top.Children.Add(badge);
            top.Children.Add(texts);
            top.Children.Add(colorChip);
            top.Children.Add(sw);

            // раскрывающаяся панель цвета
            var swatchRow = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var dots = new List<(Border Ring, string Hex)>();
            var resetText = T("Без цвета", 12, Brushes.White, true);
            var reset = new Border
            {
                CornerRadius = new CornerRadius(13),
                Padding = new Thickness(12, 0, 12, 0),
                Height = 26,
                Margin = new Thickness(0, 0, 10, 8),
                Cursor = Cursors.Hand,
                Child = resetText
            };
            resetText.VerticalAlignment = VerticalAlignment.Center;

            void Mark()
            {
                foreach (var d in dots)
                    d.Ring.BorderBrush = cfg.UseColor && string.Equals(cfg.Color, d.Hex, StringComparison.OrdinalIgnoreCase) ? Brushes.White : Brushes.Transparent;
                reset.Background = cfg.UseColor ? ChipOff : Active;
                dot.Background = cfg.UseColor
                    ? Br((Color)ColorConverter.ConvertFromString(cfg.Color))
                    : Br(Color.FromArgb(0x55, 255, 255, 255));
            }

            reset.MouseLeftButtonUp += (_, _) =>
            {
                cfg.UseColor = false;
                m.Restyle(info.Id);
                s.Save();
                Mark();
            };
            swatchRow.Children.Add(reset);

            foreach (var hex in Swatches)
            {
                var color = (Color)ColorConverter.ConvertFromString(hex);
                var ring = new Border
                {
                    Width = 28,
                    Height = 28,
                    CornerRadius = new CornerRadius(14),
                    BorderThickness = new Thickness(2),
                    BorderBrush = Brushes.Transparent,
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    ToolTip = hex,
                    Padding = new Thickness(2),
                    Child = new Border { CornerRadius = new CornerRadius(11), Background = Br(color) }
                };
                var hx = hex;
                ring.MouseLeftButtonUp += (_, _) =>
                {
                    cfg.Color = hx;
                    cfg.UseColor = true;
                    m.Restyle(info.Id);
                    s.Save();
                    Mark();
                };
                dots.Add((ring, hex));
                swatchRow.Children.Add(ring);
            }

            var strength = new Slider { Minimum = 0.1, Maximum = 0.8, Value = cfg.Strength, Margin = new Thickness(0, 4, 0, 0) };
            strength.ValueChanged += (_, _) => { cfg.Strength = strength.Value; m.Restyle(info.Id); };
            strength.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => s.Save()));

            var panel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 14, 0, 0) };
            panel.Children.Add(swatchRow);
            panel.Children.Add(T("Насыщенность цвета", 12, Muted));
            panel.Children.Add(strength);
            panel.Children.Add(new Border
            {
                Margin = new Thickness(0, 14, 0, 0),
                Child = SliderRow("Размер этого виджета", 0.7, 1.6, cfg.Scale <= 0 ? 1 : cfg.Scale, 0.05,
                    v => Math.Round(v * 100) + "%",
                    v => { cfg.Scale = v; m.Restyle(info.Id); },
                    () => s.Save())
            });
            if (info.Id == "player") panel.Children.Add(PlayerOptions(cfg));
            if (info.Id == "photo") panel.Children.Add(PhotoOptions(cfg));

            colorChip.MouseLeftButtonUp += (_, _) =>
                panel.Visibility = panel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            Mark();

            var stack = new StackPanel();
            stack.Children.Add(top);
            stack.Children.Add(panel);
            var card = Card(stack);
            cards.Add((card, (info.Title + " " + info.Description).ToLowerInvariant()));
            total++;
            pageWidgets.Children.Add(card);
        }

        var noResults = T("Ничего не найдено", 14, Muted);
        noResults.HorizontalAlignment = HorizontalAlignment.Center;
        noResults.Margin = new Thickness(0, 24, 0, 0);
        noResults.Visibility = Visibility.Collapsed;
        pageWidgets.Children.Add(noResults);

        void Filter()
        {
            var q = searchText.Text.Trim().ToLowerInvariant();
            placeholder.Visibility = searchText.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            int shown = 0;
            foreach (var c in cards)
            {
                bool vis = q.Length == 0 || c.Text.Contains(q);
                c.Card.Visibility = vis ? Visibility.Visible : Visibility.Collapsed;
                if (vis) shown++;
            }
            noResults.Visibility = shown == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
        searchText.TextChanged += (_, _) => Filter();

        void UpdateCount()
        {
            int enabled = 0;
            foreach (var w2 in WidgetManager.All) if (m.IsOpen(w2.Id)) enabled++;
            count.Text = "Включено " + enabled + " из " + total;
        }
        refreshers.Add(UpdateCount);
        UpdateCount();

        // ---- вкладка "Оформление" ----
        string[] fonts = { "Segoe UI", "Bahnschrift", "Calibri", "Verdana", "Georgia", "Consolas", "Trebuchet MS" };

        void ApplyPreset(StylePreset p)
        {
            p.ApplyTo(s);
            m.ApplyRefreshInterval();
            m.RestyleAll();
            m.RefreshAll(true);
            s.Save();
            BuildLook();   // ползунки и переключатели показывают новые значения
        }

        Border StyleChip(StylePreset p, bool deletable)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(T(p.Name, 14, Brushes.White, true));
            if (deletable)
            {
                var x = T("×", 17, Muted);
                x.Margin = new Thickness(9, -2, 0, 0);
                x.Cursor = Cursors.Hand;
                x.MouseLeftButtonUp += (_, e) => { e.Handled = true; s.Styles.Remove(p); s.Save(); BuildLook(); };
                row.Children.Add(x);
            }
            var chip = new Border
            {
                Background = ChipOff,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(0, 0, 8, 8),
                Cursor = Cursors.Hand,
                Child = row
            };
            chip.MouseLeftButtonUp += (_, _) => ApplyPreset(p);
            return chip;
        }

        void BuildLook()
        {
            pageLook.Children.Clear();

            // стили: готовые и свои
            var stylePanel = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            foreach (var p in StylePreset.BuiltIn) stylePanel.Children.Add(StyleChip(p, false));
            foreach (var p in s.Styles) stylePanel.Children.Add(StyleChip(p, true));

            var nameBox = new TextBox
            {
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Foreground = Brushes.White,
                CaretBrush = Brushes.White,
                FontSize = 14,
                Padding = new Thickness(0),
                MaxLength = 24,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            var nameHint = T("Название нового стиля", 14, Muted);
            nameHint.IsHitTestVisible = false;
            nameHint.VerticalAlignment = VerticalAlignment.Center;
            nameBox.TextChanged += (_, _) => nameHint.Visibility = nameBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            var nameGrid = new Grid();
            nameGrid.Children.Add(nameBox);
            nameGrid.Children.Add(nameHint);
            var nameBorder = new Border
            {
                Background = ChipOff,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(12, 7, 12, 7),
                Child = nameGrid
            };
            var saveText = T("Сохранить текущий", 13, ChipOnText, true);
            var save = new Border
            {
                Background = ChipOn,
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(14, 7, 14, 7),
                Margin = new Thickness(10, 0, 0, 0),
                Cursor = Cursors.Hand,
                Child = saveText
            };
            save.MouseLeftButtonUp += (_, _) =>
            {
                var nm = nameBox.Text.Trim();
                if (nm.Length == 0) nm = "Мой стиль " + (s.Styles.Count + 1);
                var p = StylePreset.From(s);
                p.Name = nm;
                s.Styles.Add(p);
                s.Save();
                BuildLook();
            };
            var saveRow = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            saveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            saveRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(save, 1);
            saveRow.Children.Add(nameBorder);
            saveRow.Children.Add(save);

            var stylesBox = new StackPanel();
            stylesBox.Children.Add(T("Стили", 15, null, true));
            var stylesDesc = T("Готовые и твои. Нажми, чтобы применить. Свой стиль сохраняется из текущих настроек ниже.", 12, Muted);
            stylesDesc.TextWrapping = TextWrapping.Wrap;
            stylesDesc.Margin = new Thickness(0, 2, 0, 0);
            stylesBox.Children.Add(stylesDesc);
            stylesBox.Children.Add(stylePanel);
            stylesBox.Children.Add(saveRow);
            pageLook.Children.Add(Card(stylesBox));

            // размеры и форма
            pageLook.Children.Add(Card(SliderRow("Размер", 0.7, 1.6, s.Scale, 0.05, v => Math.Round(v * 100) + "%",
                v => { s.Scale = v; m.RestyleAll(); }, () => s.Save())));
            pageLook.Children.Add(Card(SliderRow("Размытие", 0, 12, s.Blur, 1, v => ((int)v).ToString(),
                v => { s.Blur = (int)v; m.RefreshAll(true); }, () => s.Save())));
            pageLook.Children.Add(Card(SliderRow("Скругление углов", 0, 36, s.Corner, 0, v => ((int)v).ToString(),
                v => { s.Corner = v; m.RestyleAll(); }, () => s.Save())));
            pageLook.Children.Add(Card(SliderRow("Толщина рамки", 0, 4, s.BorderWidth, 0.5, v => v.ToString("0.#"),
                v => { s.BorderWidth = v; m.RestyleAll(); }, () => s.Save())));
            pageLook.Children.Add(Card(SliderRow("Яркость рамки", 0.1, 1, s.BorderAlpha, 0.05, v => Math.Round(v * 100) + "%",
                v => { s.BorderAlpha = v; m.RestyleAll(); }, () => s.Save())));

            // шрифт: каждая кнопка написана своим шрифтом
            var fontChips = new List<Border>();
            var fontPanel = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            void PickFont()
            {
                for (int k = 0; k < fontChips.Count; k++)
                {
                    bool on2 = string.Equals(fonts[k], s.Font, StringComparison.OrdinalIgnoreCase);
                    fontChips[k].Background = on2 ? ChipOn : ChipOff;
                    ((TextBlock)fontChips[k].Child).Foreground = on2 ? ChipOnText : Brushes.White;
                }
            }
            for (int i = 0; i < fonts.Length; i++)
            {
                int fi = i;
                var ft = T(fonts[i], 14, Brushes.White, true);
                try { ft.FontFamily = new FontFamily(fonts[i]); } catch { }
                var fchip = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 7, 14, 7),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Child = ft
                };
                fchip.MouseLeftButtonUp += (_, _) =>
                {
                    s.Font = fonts[fi];
                    m.RestyleAll();
                    s.Save();
                    PickFont();
                };
                fontChips.Add(fchip);
                fontPanel.Children.Add(fchip);
            }
            PickFont();
            var fontBox = new StackPanel();
            fontBox.Children.Add(T("Шрифт", 15, null, true));
            fontBox.Children.Add(fontPanel);
            pageLook.Children.Add(Card(fontBox));

            pageLook.Children.Add(Card(SwitchRow("Тёмное стекло", "Тёмная подложка вместо светлой.", s.Dark,
                on => { s.Dark = on; m.RestyleAll(); s.Save(); })));

            // частота фона: набор "чипов"
            var opts = new (string Name, int Ms)[] { ("Выкл", 0), ("1", 1000), ("2", 500), ("5", 200), ("15", 66), ("30", 33), ("60", 16) };
            int cur = Array.FindIndex(opts, o => o.Ms == s.RefreshMs);
            if (cur < 0) cur = 4;
            var chips = new List<Border>();
            var chipPanel = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
            void Pick(int i)
            {
                for (int k = 0; k < chips.Count; k++)
                {
                    chips[k].Background = k == i ? ChipOn : ChipOff;
                    ((TextBlock)chips[k].Child).Foreground = k == i ? ChipOnText : Brushes.White;
                }
            }
            for (int i = 0; i < opts.Length; i++)
            {
                int idx = i;
                var label = T(opts[i].Name, 14, Brushes.White, true);
                var chip = new Border
                {
                    CornerRadius = new CornerRadius(10),
                    Padding = new Thickness(14, 7, 14, 7),
                    Margin = new Thickness(0, 0, 8, 8),
                    Cursor = Cursors.Hand,
                    Child = label
                };
                chip.MouseLeftButtonUp += (_, _) =>
                {
                    Pick(idx);
                    s.RefreshMs = opts[idx].Ms;
                    m.ApplyRefreshInterval();
                    s.Save();
                };
                chips.Add(chip);
                chipPanel.Children.Add(chip);
            }
            Pick(cur);
            var rateBox = new StackPanel();
            rateBox.Children.Add(T("Частота фона", 15, null, true));
            var rateDesc = T("Кадров в секунду. Чем больше, тем плавнее стекло, но выше нагрузка.", 12, Muted);
            rateDesc.TextWrapping = TextWrapping.Wrap;
            rateDesc.Margin = new Thickness(0, 2, 0, 0);
            rateBox.Children.Add(rateDesc);
            rateBox.Children.Add(chipPanel);
            pageLook.Children.Add(Card(rateBox));

            pageLook.Children.Add(Card(SwitchRow("Видны на скриншотах",
                "Виджеты попадают в скриншоты и запись экрана (немного медленнее).", s.ShowInScreenshots,
                on => { s.ShowInScreenshots = on; m.ApplyRefreshInterval(); s.Save(); })));
        }
        BuildLook();

        // ---- сборка окна ----
        var body = new StackPanel { Margin = new Thickness(24, 0, 24, 24) };
        body.Children.Add(pageWidgets);
        body.Children.Add(pageLook);
        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        var verText = T("Версия " + (ver != null ? ver.ToString(3) : "?"), 11, Muted);
        verText.HorizontalAlignment = HorizontalAlignment.Center;
        verText.Margin = new Thickness(0, 6, 0, 0);
        body.Children.Add(verText);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = body
        };

        var top2 = new StackPanel();
        top2.Children.Add(header);
        top2.Children.Add(tabBar);
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        Grid.SetRow(scroll, 1);
        root.Children.Add(top2);
        root.Children.Add(scroll);
        Content = root;

        Action refresh = () => { foreach (var r in refreshers) r(); };
        m.Changed += refresh;
        Closed += (_, _) => { m.Changed -= refresh; s.Save(); _inst = null; };
    }
}
