using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace Widgets;

// Виджет "Фото" (бета): показывает подборку фото и листает их сам. Фото подбираются под 1-3 цвета,
// которые можно взять пипеткой с экрана, из обоев или из акцента Windows. Источник: Wikimedia Commons.
public sealed class PhotoWidget : GlassWindow
{
    const int MaxPhotos = 12;

    sealed record Entry(string Path, string Credit);

    readonly Grid _stage = new();
    readonly DispatcherTimer _slide = new();
    int _everySec = -1;                    // как часто листать, секунды (0 = не листать)
    int _idx;                              // номер показанного фото
    bool _choosing;
    List<Color> _colors = new();           // выбранные цвета для подбора (до трёх)
    bool _all;                             // true: фото должно подходить ко всем цветам сразу
    List<Photos.Candidate> _cands = new();
    int _page;
    int _searchGen, _thumbGen;             // номера запросов: ответы от прошлых запросов игнорируем
    TextBlock? _status;
    WrapPanel? _colorRow;
    readonly Border[] _thumbs = new Border[3];

    public PhotoWidget(AppSettings settings) : base("photo", settings, 320, 240)
    {
        Body = new Border { Padding = new Thickness(8), Child = _stage };
        _slide.Tick += (_, _) => Next(true);
        Closed += (_, _) => _slide.Stop();
        ApplyInterval();
        Render();
    }

    // Подхватывает настройки из каталога: как часто менять фото.
    protected override void OnStyled() => ApplyInterval();

    void ApplyInterval()
    {
        int sec = int.TryParse(GetData("photo_every", "60"), out var v) ? Math.Max(0, v) : 60;
        if (sec == _everySec) return;
        _everySec = sec;
        _slide.Stop();
        if (sec > 0)
        {
            _slide.Interval = TimeSpan.FromSeconds(sec);
            _slide.Start();
        }
    }

    // ---- список фото и выбранные цвета хранятся в настройках виджета ----
    List<Entry> LoadList()
    {
        var list = new List<Entry>();
        foreach (var line in GetData("photos").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t');
            if (parts.Length >= 1 && File.Exists(parts[0])) list.Add(new Entry(parts[0], parts.Length > 1 ? parts[1] : ""));
        }
        // фото из прошлых версий (одно фото)
        var old = GetData("photo");
        if (list.Count == 0 && old != "" && File.Exists(old)) list.Add(new Entry(old, GetData("credit")));
        return list;
    }

    void SaveList(List<Entry> list)
    {
        SetData("photos", string.Join("\n", list.Select(e => e.Path + "\t" + e.Credit.Replace('\t', ' ').Replace('\n', ' '))));
        SetData("photo", "");   // старый формат больше не нужен
    }

    List<Color> LoadColors()
    {
        var res = new List<Color>();
        foreach (var hex in GetData("colors").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            try { res.Add((Color)ColorConverter.ConvertFromString(hex)); } catch { }
        }
        return res.Take(3).ToList();
    }

    void SaveColors() =>
        SetData("colors", string.Join(",", _colors.Select(c => "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2"))));

    // Перестраивает содержимое под текущее состояние: подбор, показ фото или пусто.
    void Render(bool animate = false)
    {
        _stage.Children.Clear();
        if (_choosing)
        {
            SetBaseSize(400, 350);
            _stage.Children.Add(ChoosePanel());
            return;
        }
        SetBaseSize(320, 240);
        var list = LoadList();
        if (list.Count == 0) { _stage.Children.Add(EmptyPanel()); return; }
        _idx = Math.Clamp(_idx, 0, list.Count - 1);
        var view = PhotoView(list);
        _stage.Children.Add(view);
        if (animate) view.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, 1.0, TimeSpan.FromMilliseconds(450)));
    }

    static Border Chip(string text, Action click)
    {
        var p = Ctl.Pill(text, click);
        p.Background = Ui.Track;
        return p;
    }

    UIElement EmptyPanel()
    {
        var t = Ui.Text(15, null, true);
        t.Text = "Фото пока нет";
        t.HorizontalAlignment = HorizontalAlignment.Center;
        var d = Ui.Text(12, Ui.Sub);
        d.Text = "Подберём под цвета, которые выберешь пипеткой, из обоев или из акцента Windows";
        d.TextWrapping = TextWrapping.Wrap;
        d.TextAlignment = TextAlignment.Center;
        d.Margin = new Thickness(0, 4, 0, 12);
        var b = Chip("Подобрать фото", StartChoose);
        b.HorizontalAlignment = HorizontalAlignment.Center;
        b.Margin = new Thickness(0);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12), Children = { t, d, b } };
    }

    FrameworkElement PhotoView(List<Entry> list)
    {
        var e = list[_idx];
        var img = Photos.LoadLocal(e.Path);
        var photo = new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = img == null ? Ui.Track : new ImageBrush(img) { Stretch = Stretch.UniformToFill }
        };

        // нижняя полоса: подпись автора слева, листалка справа
        var credit = Ui.Text(10, Brushes.White);
        credit.Text = "Фото: " + e.Credit + " · Wikimedia Commons";
        credit.TextTrimming = TextTrimming.CharacterEllipsis;
        credit.VerticalAlignment = VerticalAlignment.Bottom;
        credit.Margin = new Thickness(12, 0, 8, 8);
        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.Children.Add(credit);
        if (list.Count > 1)
        {
            var cnt = Ui.Text(11, Brushes.White, true);
            cnt.Text = (_idx + 1) + " / " + list.Count;
            cnt.VerticalAlignment = VerticalAlignment.Center;
            cnt.Margin = new Thickness(6, 0, 6, 0);
            var pager = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 0, 8, 4),
                Children =
                {
                    Ctl.Button(Ctl.Prev, 11, false, () => Step(-1), 26, 0),
                    cnt,
                    Ctl.Button(Ctl.Next, 11, false, () => Step(1), 26, 0)
                }
            };
            Grid.SetColumn(pager, 1);
            bar.Children.Add(pager);
        }
        var shade = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            CornerRadius = new CornerRadius(0, 0, 14, 14),
            Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xAA, 0, 0, 0), 90),
            Padding = new Thickness(0, 18, 0, 0),
            Child = bar
        };

        // сверху справа: добавить ещё фото, убрать это
        var add = Ctl.Pill("+ Фото", StartChoose);
        var del = Ctl.Pill("Убрать", RemoveCurrent);
        del.Margin = new Thickness(0);
        var tools = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0x88, 0, 0, 0)),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { add, del } }
        };

        var g = new Grid();
        g.Children.Add(photo);
        g.Children.Add(shade);
        g.Children.Add(tools);
        return g;
    }

    void Step(int d)
    {
        var n = LoadList().Count;
        if (n < 2) return;
        _idx = (_idx + d + n) % n;
        Render(true);
        // после ручного листания автосмена отсчитывается заново
        if (_everySec > 0) { _slide.Stop(); _slide.Start(); }
    }

    void Next(bool animate)
    {
        if (_choosing) return;
        var n = LoadList().Count;
        if (n < 2) return;
        _idx = (_idx + 1) % n;
        Render(animate);
    }

    void RemoveCurrent()
    {
        var list = LoadList();
        if (list.Count == 0) return;
        list.RemoveAt(Math.Clamp(_idx, 0, list.Count - 1));
        SaveList(list);
        _idx = Math.Max(0, _idx - 1);
        Render();
    }

    // ---- подбор ----
    void StartChoose()
    {
        _choosing = true;
        _cands = new List<Photos.Candidate>();
        _page = 0;
        _colors = LoadColors();
        _all = GetData("mode") == "all";
        if (_colors.Count == 0)   // первый раз: берём цвет обоев (или акцент), дальше можно менять
        {
            _colors.Add(Palette.Wallpaper() ?? Palette.Accent());
            SaveColors();
        }
        Render();
        _ = LoadCandidates();
    }

    void SetStatus(string text)
    {
        if (_status != null) _status.Text = text;
    }

    void AddColor(Color c)
    {
        if (_colors.Count >= 3)
        {
            SetStatus("Не больше трёх цветов. Нажми на кружок, чтобы убрать лишний.");
            return;
        }
        _colors.Add(c);
        SaveColors();
        BuildColorRow();
        SetStatus("Цвет добавлен. Нажми «Искать».");
    }

    // Строка цветов: кружки выбранных цветов (нажатие убирает), кнопки добавления, режим и "Искать".
    void BuildColorRow()
    {
        if (_colorRow == null) return;
        _colorRow.Children.Clear();

        var label = Ui.Text(13, null, true);
        label.Text = "Цвета:";
        label.VerticalAlignment = VerticalAlignment.Center;
        label.Margin = new Thickness(0, 0, 8, 6);
        _colorRow.Children.Add(label);

        foreach (var c in _colors.ToList())
        {
            var col = c;
            var dot = new Border
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Margin = new Thickness(0, 0, 8, 6),
                Background = new SolidColorBrush(col),
                BorderBrush = Brushes.White,
                BorderThickness = new Thickness(1.5),
                Cursor = System.Windows.Input.Cursors.Hand,
                ToolTip = "Нажми, чтобы убрать"
            };
            dot.MouseLeftButtonDown += (_, e) => e.Handled = true;
            dot.MouseLeftButtonUp += (_, _) =>
            {
                _colors.Remove(col);
                SaveColors();
                BuildColorRow();
            };
            _colorRow.Children.Add(dot);
        }

        Border Small(string text, Action click, bool strong = false)
        {
            var b = Chip(text, click);
            b.Margin = new Thickness(0, 0, 6, 6);
            if (strong)
            {
                b.Background = new SolidColorBrush(Color.FromArgb(0x99, 255, 255, 255));
                ((TextBlock)b.Child).Foreground = Brushes.Black;
            }
            return b;
        }

        _colorRow.Children.Add(Small("+ Пипетка", () => ColorPicker.Pick(c => { if (c != null) AddColor(c.Value); })));
        _colorRow.Children.Add(Small("Обои", () =>
        {
            var w = Palette.Wallpaper();
            if (w != null) AddColor(w.Value); else SetStatus("Не удалось определить цвет обоев.");
        }));
        _colorRow.Children.Add(Small("Акцент", () => AddColor(Palette.Accent())));
        if (_colors.Count > 1)
            _colorRow.Children.Add(Small(_all ? "Все цвета" : "Любой цвет", () =>
            {
                _all = !_all;
                SetData("mode", _all ? "all" : "any");
                BuildColorRow();
            }));
        _colorRow.Children.Add(Small("Искать", () => _ = LoadCandidates(), true));
    }

    UIElement ChoosePanel()
    {
        var grid = new Grid { Margin = new Thickness(6) };
        for (int r = 0; r < 5; r++)
            grid.RowDefinitions.Add(new RowDefinition { Height = r == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

        // строка 0: заголовок и выход
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Ui.Text(14, null, true);
        title.Text = "Подбор фото (бета)";
        title.VerticalAlignment = VerticalAlignment.Center;
        var back = Chip("Назад", () => { _choosing = false; _searchGen++; _thumbGen++; Render(); });
        back.Margin = new Thickness(0);
        Grid.SetColumn(back, 1);
        head.Children.Add(title);
        head.Children.Add(back);
        grid.Children.Add(head);

        // строка 1: цвета
        _colorRow = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        Grid.SetRow(_colorRow, 1);
        grid.Children.Add(_colorRow);

        // строка 2: подсказка или ошибка
        _status = Ui.Text(12, Ui.Sub);
        _status.TextWrapping = TextWrapping.Wrap;
        _status.Margin = new Thickness(0, 4, 0, 6);
        Grid.SetRow(_status, 2);
        grid.Children.Add(_status);

        // строка 3: три варианта
        var thumbs = new UniformGrid { Columns = 3 };
        for (int i = 0; i < 3; i++)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(10),
                Margin = new Thickness(3),
                Cursor = System.Windows.Input.Cursors.Hand,
                Background = Ui.Track
            };
            var bb = b;
            b.MouseLeftButtonDown += (_, e) => e.Handled = true;
            b.MouseLeftButtonUp += (_, _) => _ = PickAsync(bb);
            _thumbs[i] = b;
            thumbs.Children.Add(b);
        }
        Grid.SetRow(thumbs, 3);
        grid.Children.Add(thumbs);

        // строка 4: другие варианты
        var more = Chip("Другие варианты", () =>
        {
            int pages = Math.Max(1, (_cands.Count + 2) / 3);
            if (_cands.Count == 0 || _page + 1 >= pages) { _ = LoadCandidates(); return; }   // закончились: ищем заново
            _page++;
            UpdateThumbs();
        });
        more.Margin = new Thickness(0, 8, 0, 0);
        more.HorizontalAlignment = HorizontalAlignment.Left;
        Grid.SetRow(more, 4);
        grid.Children.Add(more);

        BuildColorRow();
        return grid;
    }

    async Task LoadCandidates()
    {
        if (_colors.Count == 0) { SetStatus("Добавь хотя бы один цвет."); return; }
        int gen = ++_searchGen;
        SetStatus("Подбираю фото под цвета, это может занять до полминуты…");
        try
        {
            var list = await Photos.Search(_colors.ToList(), _all);
            if (gen != _searchGen) return;
            _cands = list;
            _page = 0;
            SetStatus(list.Count == 0 ? "Ничего не нашлось. Попробуй другие цвета или режим «Любой цвет»." : "Нажми на фото, которое нравится.");
            UpdateThumbs();
        }
        catch (Exception ex)
        {
            if (gen != _searchGen) return;
            Log.Once("фото: " + ex.Message);
            SetStatus("Не удалось связаться с сервисом фото. Проверь интернет.");
        }
    }

    void UpdateThumbs()
    {
        int gen = ++_thumbGen;
        for (int i = 0; i < 3; i++)
        {
            var b = _thumbs[i];
            if (b == null) continue;
            int ci = _page * 3 + i;
            b.Background = Ui.Track;
            if (ci >= _cands.Count) { b.Tag = null; continue; }
            var c = _cands[ci];
            b.Tag = c;
            _ = LoadThumb(b, c, gen);
        }
    }

    async Task LoadThumb(Border b, Photos.Candidate c, int gen)
    {
        try
        {
            var bi = await Photos.Thumb(c);
            if (gen != _thumbGen) return;
            b.Background = new ImageBrush(bi) { Stretch = Stretch.UniformToFill };
        }
        catch (Exception ex) { Log.Once("фото (миниатюра): " + ex.Message); }
    }

    // Выбранное фото скачивается и ДОБАВЛЯЕТСЯ к остальным (не заменяет их).
    async Task PickAsync(Border b)
    {
        if (b.Tag is not Photos.Candidate c) return;
        SetStatus("Скачиваю…");
        try
        {
            var path = await Photos.Download(c);
            var list = LoadList();
            if (!list.Any(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase)))
                list.Add(new Entry(path, c.Photographer));
            while (list.Count > MaxPhotos) list.RemoveAt(0);   // самое старое уходит
            SaveList(list);
            _idx = list.FindIndex(e => string.Equals(e.Path, path, StringComparison.OrdinalIgnoreCase));
            Photos.Cleanup(list.Select(e => e.Path));
            _choosing = false;
            _searchGen++;
            _thumbGen++;
            Render();
        }
        catch (Exception ex)
        {
            Log.Once("фото (загрузка): " + ex.Message);
            SetStatus("Не получилось скачать, попробуй другое фото.");
        }
    }
}
