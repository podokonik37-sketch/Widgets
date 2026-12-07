using System;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Widgets;

// Окно каталога: добавить/убрать виджет, настроить цвет и плотность стекла.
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

    static readonly string[] Swatches = { "#7C9CFF", "#5DDBB0", "#FF8FAB", "#FFC15E", "#B28CFF", "#FF7A59" };

    static TextBlock T(string text, double size, Brush? fg = null, bool medium = false)
    {
        var t = Ui.Text(size, fg, medium);
        t.Text = text;
        return t;
    }

    CatalogWindow(AppSettings s, WidgetManager m)
    {
        Title = "Каталог виджетов";
        Width = 480;
        Height = 640;
        Background = new SolidColorBrush(Color.FromRgb(0x1B, 0x1E, 0x2E));
        Foreground = Brushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var refreshers = new List<Action>();
        var root = new StackPanel { Margin = new Thickness(18) };

        root.Children.Add(T("Виджеты для рабочего стола", 22, null, true));
        root.Children.Add(T("Добавь виджет, а размытие, скругление и цвет настрой под себя.", 13, Ui.Sub));

        // общий стиль стекла
        WrapPanel Row(string label, FrameworkElement sl)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
            var lab = T(label, 13);
            lab.Width = 150;
            lab.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(lab);
            row.Children.Add(sl);
            return row;
        }
        var blur = new Slider { Minimum = 0, Maximum = 12, Value = s.Blur, Width = 200, IsSnapToTickEnabled = true, TickFrequency = 1 };
        blur.ValueChanged += (_, _) => { s.Blur = (int)blur.Value; m.RefreshAll(true); };
        var corner = new Slider { Minimum = 0, Maximum = 36, Value = s.Corner, Width = 200 };
        corner.ValueChanged += (_, _) => { s.Corner = corner.Value; m.RestyleAll(); };
        foreach (var sl in new[] { blur, corner })
            sl.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => s.Save()));
        var dark = new CheckBox { Content = "Тёмное стекло", IsChecked = s.Dark, Foreground = Brushes.White, Margin = new Thickness(0, 8, 0, 14) };
        RoutedEventHandler onDark = (_, _) => { s.Dark = dark.IsChecked == true; m.RestyleAll(); s.Save(); };
        dark.Checked += onDark;
        dark.Unchecked += onDark;
        root.Children.Add(Row("Размытие", blur));
        root.Children.Add(Row("Скругление углов", corner));

        var opts = new (string Name, int Ms)[] { ("Не обновлять", 0), ("Раз в секунду", 1000), ("2 раза в секунду", 500), ("5 раз в секунду", 200), ("15 раз в секунду", 66), ("30 раз в секунду", 33), ("60 раз в секунду", 16) };
        var refreshBox = new ComboBox { Width = 200 };
        foreach (var o in opts) refreshBox.Items.Add(o.Name);
        int idx = Array.FindIndex(opts, o => o.Ms == s.RefreshMs);
        refreshBox.SelectedIndex = idx < 0 ? 4 : idx;
        refreshBox.SelectionChanged += (_, _) =>
        {
            if (refreshBox.SelectedIndex < 0) return;
            s.RefreshMs = opts[refreshBox.SelectedIndex].Ms;
            m.ApplyRefreshInterval();
            s.Save();
        };
        root.Children.Add(Row("Частота фона", refreshBox));

        var shots = new CheckBox
        {
            Content = new TextBlock { Text = "Виджеты видны на скриншотах и записи экрана (немного медленнее)", TextWrapping = TextWrapping.Wrap, MaxWidth = 380, Foreground = Brushes.White },
            IsChecked = s.ShowInScreenshots,
            Margin = new Thickness(0, 8, 0, 0)
        };
        RoutedEventHandler onShots = (_, _) => { s.ShowInScreenshots = shots.IsChecked == true; m.ApplyRefreshInterval(); s.Save(); };
        shots.Checked += onShots;
        shots.Unchecked += onShots;
        root.Children.Add(shots);
        root.Children.Add(dark);

        foreach (var w in WidgetManager.All)
        {
            var info = w;
            var cfg = s.Get(info.Id);

            var btn = new Button { Padding = new Thickness(14, 6, 14, 6), MinWidth = 90, VerticalAlignment = VerticalAlignment.Center };
            Action upd = () => btn.Content = m.IsOpen(info.Id) ? "Убрать" : "Добавить";
            upd();
            refreshers.Add(upd);
            btn.Click += (_, _) => { if (m.IsOpen(info.Id)) m.Hide(info.Id); else m.Show(info); };

            var names = new StackPanel();
            names.Children.Add(T(info.Title, 15, null, true));
            names.Children.Add(T(info.Description, 12, Ui.Sub));

            var top = new Grid();
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(btn, 1);
            top.Children.Add(names);
            top.Children.Add(btn);

            // цвет по желанию
            var use = new CheckBox
            {
                Content = "Свой цвет",
                IsChecked = cfg.UseColor,
                Foreground = Brushes.White,
                VerticalAlignment = VerticalAlignment.Center
            };
            RoutedEventHandler onUse = (_, _) =>
            {
                cfg.UseColor = use.IsChecked == true;
                m.Restyle(info.Id);
                s.Save();
            };
            use.Checked += onUse;
            use.Unchecked += onUse;

            var colorRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            colorRow.Children.Add(use);
            foreach (var hex in Swatches)
            {
                var color = (Color)ColorConverter.ConvertFromString(hex);
                var dot = new Border
                {
                    Width = 22,
                    Height = 22,
                    CornerRadius = new CornerRadius(11),
                    Background = new SolidColorBrush(color),
                    Margin = new Thickness(8, 0, 0, 0),
                    Cursor = Cursors.Hand,
                    ToolTip = hex
                };
                dot.MouseLeftButtonUp += (_, _) =>
                {
                    cfg.Color = hex;
                    cfg.UseColor = true;
                    use.IsChecked = true;
                    m.Restyle(info.Id);
                    s.Save();
                };
                colorRow.Children.Add(dot);
            }

            var str = new Slider { Minimum = 0.1, Maximum = 0.8, Value = cfg.Strength, Width = 90, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Насыщенность цвета" };
            str.ValueChanged += (_, _) => { cfg.Strength = str.Value; m.Restyle(info.Id); };
            str.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => s.Save()));
            colorRow.Children.Add(str);

            var stack = new StackPanel();
            stack.Children.Add(top);
            stack.Children.Add(colorRow);

            root.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x26, 0x2A, 0x3F)),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14),
                Margin = new Thickness(0, 0, 0, 10),
                Child = stack
            });
        }

        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        root.Children.Add(T("Версия " + (ver != null ? ver.ToString(3) : "?"), 11, Ui.Sub));

        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };

        Action refresh = () => { foreach (var r in refreshers) r(); };
        m.Changed += refresh;
        Closed += (_, _) => { m.Changed -= refresh; s.Save(); _inst = null; };
    }
}
