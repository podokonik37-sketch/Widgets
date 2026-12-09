using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;

namespace Widgets;

// Виджет "Фото": показывает одно фото. Фото подбирается под главный цвет обоев или акцент Windows
// (поиск по цвету на Pexels), на выбор три варианта.
public sealed class PhotoWidget : GlassWindow
{
    static readonly (string Name, string Query)[] Topics =
    {
        ("Природа", "nature"), ("Город", "city"), ("Космос", "space"),
        ("Море", "sea"), ("Абстракция", "abstract"), ("Минимализм", "minimal")
    };

    readonly Grid _stage = new();
    bool _choosing;
    List<Photos.Candidate> _cands = new();
    int _page;
    int _searchGen, _thumbGen;            // номера запросов: ответы от прошлых запросов игнорируем
    TextBlock? _status;
    Border? _dot, _wallPill, _accentPill;
    readonly Border[] _thumbs = new Border[3];
    readonly List<Border> _topicPills = new();

    public PhotoWidget(AppSettings settings) : base("photo", settings, 320, 240)
    {
        Body = new Border { Padding = new Thickness(8), Child = _stage };
        Render();
    }

    // Перестраивает содержимое под текущее состояние: нужен ключ, подбор, показ фото или пусто.
    void Render()
    {
        _stage.Children.Clear();
        if (GetData("key") == "")
        {
            SetBaseSize(320, 240);
            _stage.Children.Add(KeyPanel());
            return;
        }
        if (_choosing)
        {
            SetBaseSize(390, 340);
            _stage.Children.Add(ChoosePanel());
            return;
        }
        SetBaseSize(320, 240);
        var path = GetData("photo");
        _stage.Children.Add(path != "" && File.Exists(path) ? PhotoView(path) : EmptyPanel());
    }

    static Border Chip(string text, Action click)
    {
        var p = Ctl.Pill(text, click);
        p.Background = Ui.Track;
        return p;
    }

    UIElement KeyPanel()
    {
        var title = Ui.Text(15, null, true);
        title.Text = "Фото под цвет";
        var hint = Ui.Text(12, Ui.Sub);
        hint.Text = "Нужен бесплатный ключ Pexels: pexels.com/api (регистрация занимает минуту).";
        hint.TextWrapping = TextWrapping.Wrap;
        hint.Margin = new Thickness(0, 4, 0, 12);
        var box = new HintBox("Вставь ключ сюда");
        var save = Chip("Сохранить", () =>
        {
            var k = box.Box.Text.Trim();
            if (k.Length == 0) return;
            SetData("key", k);
            Render();
        });
        save.HorizontalAlignment = HorizontalAlignment.Left;
        save.Margin = new Thickness(0, 14, 0, 0);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12), Children = { title, hint, box, save } };
    }

    UIElement EmptyPanel()
    {
        var t = Ui.Text(15, null, true);
        t.Text = "Фото пока нет";
        t.HorizontalAlignment = HorizontalAlignment.Center;
        var d = Ui.Text(12, Ui.Sub);
        d.Text = "Подберём под цвет обоев или акцента Windows";
        d.TextWrapping = TextWrapping.Wrap;
        d.TextAlignment = TextAlignment.Center;
        d.Margin = new Thickness(0, 4, 0, 12);
        var b = Chip("Подобрать фото", StartChoose);
        b.HorizontalAlignment = HorizontalAlignment.Center;
        b.Margin = new Thickness(0);
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12), Children = { t, d, b } };
    }

    UIElement PhotoView(string path)
    {
        var img = Photos.LoadLocal(path);
        var photo = new Border
        {
            CornerRadius = new CornerRadius(14),
            Background = img == null ? Ui.Track : new ImageBrush(img) { Stretch = Stretch.UniformToFill }
        };

        var credit = Ui.Text(10, Brushes.White);
        credit.Text = "Фото: " + GetData("credit") + " · Pexels";
        credit.TextTrimming = TextTrimming.CharacterEllipsis;
        credit.Margin = new Thickness(12, 18, 12, 7);
        var shade = new Border
        {
            VerticalAlignment = VerticalAlignment.Bottom,
            CornerRadius = new CornerRadius(0, 0, 14, 14),
            Background = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(0xAA, 0, 0, 0), 90),
            IsHitTestVisible = false,
            Child = credit
        };

        var change = Ctl.Pill("Сменить", StartChoose);
        change.Margin = new Thickness(0);
        var changeBox = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8),
            CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(0x88, 0, 0, 0)),
            Child = change
        };

        var g = new Grid();
        g.Children.Add(photo);
        g.Children.Add(shade);
        g.Children.Add(changeBox);
        return g;
    }

    // ---- подбор ----
    void StartChoose()
    {
        _choosing = true;
        _cands = new List<Photos.Candidate>();
        _page = 0;
        Render();
        _ = LoadCandidates();
    }

    Color GetColor() => GetData("source", "wall") == "accent"
        ? Palette.Accent()
        : Palette.Wallpaper() ?? Palette.Accent();

    int TopicIndex() => int.TryParse(GetData("topic", "0"), out var i) && i >= 0 && i < Topics.Length ? i : 0;

    void SetStatus(string text)
    {
        if (_status != null) _status.Text = text;
    }

    void Highlight()
    {
        bool accent = GetData("source", "wall") == "accent";
        if (_wallPill != null) _wallPill.Background = accent ? Brushes.Transparent : Ui.Track;
        if (_accentPill != null) _accentPill.Background = accent ? Ui.Track : Brushes.Transparent;
        int ti = TopicIndex();
        for (int i = 0; i < _topicPills.Count; i++)
            _topicPills[i].Background = i == ti ? new SolidColorBrush(Color.FromArgb(0x99, 255, 255, 255)) : Ui.Track;
        for (int i = 0; i < _topicPills.Count; i++)
            ((TextBlock)_topicPills[i].Child).Foreground = i == ti ? Brushes.Black : Brushes.White;
    }

    UIElement ChoosePanel()
    {
        _topicPills.Clear();
        var grid = new Grid { Margin = new Thickness(6) };
        for (int r = 0; r < 5; r++)
            grid.RowDefinitions.Add(new RowDefinition { Height = r == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });

        // строка 0: цвет, откуда он, выход
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        _dot = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new CornerRadius(8),
            Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Background = Ui.Track
        };
        var title = Ui.Text(14, null, true);
        title.Text = "Цвет:";
        title.VerticalAlignment = VerticalAlignment.Center;
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Children = { _dot, title } };
        _wallPill = Chip("Обои", () => { SetData("source", "wall"); Highlight(); _ = LoadCandidates(); });
        _accentPill = Chip("Акцент", () => { SetData("source", "accent"); Highlight(); _ = LoadCandidates(); });
        var back = Chip("Назад", () => { _choosing = false; _searchGen++; _thumbGen++; Render(); });
        back.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(_wallPill, 2);
        Grid.SetColumn(_accentPill, 3);
        Grid.SetColumn(back, 4);
        head.Children.Add(titleRow);
        head.Children.Add(_wallPill);
        head.Children.Add(_accentPill);
        head.Children.Add(back);
        grid.Children.Add(head);

        // строка 1: темы
        var topics = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        for (int i = 0; i < Topics.Length; i++)
        {
            int ti = i;
            var chip = Chip(Topics[i].Name, () => { SetData("topic", ti.ToString()); Highlight(); _ = LoadCandidates(); });
            chip.Margin = new Thickness(0, 0, 6, 6);
            _topicPills.Add(chip);
            topics.Children.Add(chip);
        }
        Grid.SetRow(topics, 1);
        grid.Children.Add(topics);

        // строка 2: подсказка или ошибка
        _status = Ui.Text(12, Ui.Sub);
        _status.TextWrapping = TextWrapping.Wrap;
        _status.Margin = new Thickness(0, 2, 0, 6);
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

        // строка 4: другие варианты и смена ключа
        var more = Chip("Другие варианты", () =>
        {
            if (_cands.Count == 0) { _ = LoadCandidates(); return; }
            _page = (_page + 1) % Math.Max(1, (_cands.Count + 2) / 3);
            UpdateThumbs();
        });
        var key = Chip("Сменить ключ", () => { SetData("key", ""); _choosing = false; Render(); });
        var bottom = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0), Children = { more, key } };
        Grid.SetRow(bottom, 4);
        grid.Children.Add(bottom);

        Highlight();
        return grid;
    }

    async Task LoadCandidates()
    {
        int gen = ++_searchGen;
        string key = GetData("key");
        SetStatus("Ищу фото…");
        try
        {
            var color = GetColor();
            if (_dot != null) _dot.Background = new SolidColorBrush(color);
            var list = await Photos.Search(key, Topics[TopicIndex()].Query, color);
            if (gen != _searchGen) return;
            _cands = list;
            _page = 0;
            SetStatus(list.Count == 0 ? "Ничего не нашлось, попробуй другую тему." : "Нажми на фото, которое нравится.");
            UpdateThumbs();
        }
        catch (Exception ex)
        {
            if (gen != _searchGen) return;
            Log.Once("фото: " + ex.Message);
            SetStatus(ex.Message.Contains("401") ? "Ключ не подошёл. Нажми «Сменить ключ»."
                    : ex.Message.Contains("429") ? "Слишком много запросов, попробуй чуть позже."
                    : "Не удалось связаться с Pexels. Проверь интернет.");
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

    async Task PickAsync(Border b)
    {
        if (b.Tag is not Photos.Candidate c) return;
        SetStatus("Скачиваю…");
        try
        {
            var path = await Photos.Download(c);
            SetData("photo", path);
            SetData("credit", c.Photographer);
            Photos.Cleanup(path);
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
