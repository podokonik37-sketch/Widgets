using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Widgets;

public sealed class TodoWidget : GlassWindow
{
    public class Item
    {
        public string Text { get; set; } = "";
        public bool Done { get; set; }
    }

    List<Item> _items = new();
    readonly StackPanel _list = new();
    readonly ScrollViewer _scroll;
    readonly HintBox _add = new("Новая задача, Enter");

    public TodoWidget(AppSettings settings) : base("todo", settings, 290, 300)
    {
        try { _items = JsonSerializer.Deserialize<List<Item>>(GetData("items", "[]")) ?? new(); }
        catch { _items = new(); }

        var title = Ui.Text(15, null, true);
        title.Text = "Задачи";
        _add.Margin = new Thickness(0, 8, 0, 8);
        _add.Box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            var text = _add.Box.Text.Trim();
            if (text.Length == 0) return;
            _items.Add(new Item { Text = text });
            _add.Box.Clear();
            Save();
            Rebuild();
            _scroll!.ScrollToEnd();
        };

        _scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 170, Content = _list };
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title, _add, _scroll }
        });
        Rebuild();
    }

    void Save() => SetData("items", JsonSerializer.Serialize(_items));

    void Rebuild()
    {
        _list.Children.Clear();
        foreach (var it in _items)
        {
            var item = it;
            var check = Ctl.Button(item.Done ? Ctl.Checked : Ctl.Unchecked, 16, false,
                () => { item.Done = !item.Done; Save(); Rebuild(); }, 28, 0);
            var text = Ui.Text(13);
            text.Text = item.Text;
            text.TextWrapping = TextWrapping.Wrap;
            text.VerticalAlignment = VerticalAlignment.Center;
            text.Margin = new Thickness(6, 0, 6, 0);
            if (item.Done)
            {
                text.TextDecorations = TextDecorations.Strikethrough;
                text.Opacity = 0.55;
            }
            var del = Ctl.Button(Ctl.Delete, 11, false, () => { _items.Remove(item); Save(); Rebuild(); }, 24, 0);
            del.Opacity = 0.6;

            var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(text, 1);
            Grid.SetColumn(del, 2);
            row.Children.Add(check);
            row.Children.Add(text);
            row.Children.Add(del);
            _list.Children.Add(row);
        }
    }
}
