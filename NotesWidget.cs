using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Widgets;

public sealed class NotesWidget : GlassWindow
{
    readonly HintBox _box = new("Пиши здесь…", true);
    readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromSeconds(2) };

    public NotesWidget(AppSettings settings) : base("notes", settings, 280, 230)
    {
        var title = Ui.Text(15, null, true);
        title.Text = "Заметки";
        _box.Box.Text = GetData("text");
        _box.Box.Height = 150;
        _box.Margin = new Thickness(0, 8, 0, 0);
        Body = Ui.Card(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children = { title, _box }
        });

        // сохраняем через 2 секунды после последней правки, при уходе из поля и при закрытии
        _save.Tick += (_, _) => Save();
        _box.Box.TextChanged += (_, _) => { _save.Stop(); _save.Start(); };
        _box.Box.LostKeyboardFocus += (_, _) => Save();
        Closed += (_, _) => Save();
    }

    void Save()
    {
        _save.Stop();
        if (GetData("text") != _box.Box.Text) SetData("text", _box.Box.Text);
    }
}
