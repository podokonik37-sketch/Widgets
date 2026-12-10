using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Widgets;

// Настройки одного виджета: включён ли, где стоит, цветной ли.
public class WidgetConfig
{
    public bool Enabled { get; set; }
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool UseColor { get; set; }              // false = прозрачное стекло, true = цветное
    public string Color { get; set; } = "#7C9CFF";
    public double Strength { get; set; } = 0.35;    // насыщенность цвета, 0.1..0.8
    public double Scale { get; set; } = 1.0;        // свой размер этого виджета (умножается на общий), 0.7..1.6
    public Dictionary<string, string> Data { get; set; } = new();   // свои данные виджета (заметки, задачи, дата)
}

// Набор оформления, который можно сохранить под именем и потом применить одним нажатием.
public class StylePreset
{
    public string Name { get; set; } = "";
    public double Corner { get; set; } = 22;
    public int Blur { get; set; } = 6;
    public bool Dark { get; set; }
    public double Scale { get; set; } = 1.0;
    public double BorderWidth { get; set; } = 1.0;
    public double BorderAlpha { get; set; } = 0.44;
    public string Font { get; set; } = "Segoe UI";

    public static StylePreset From(AppSettings s) => new()
    {
        Corner = s.Corner, Blur = s.Blur, Dark = s.Dark, Scale = s.Scale,
        BorderWidth = s.BorderWidth, BorderAlpha = s.BorderAlpha, Font = s.Font
    };

    public void ApplyTo(AppSettings s)
    {
        s.Corner = Corner; s.Blur = Blur; s.Dark = Dark; s.Scale = Scale;
        s.BorderWidth = BorderWidth; s.BorderAlpha = BorderAlpha; s.Font = Font;
    }

    public static readonly StylePreset[] BuiltIn =
    {
        new() { Name = "Стекло", Corner = 22, Blur = 6, Dark = false, Scale = 1.0, BorderWidth = 1, BorderAlpha = 0.44, Font = "Segoe UI" },
        new() { Name = "Графит", Corner = 14, Blur = 8, Dark = true, Scale = 1.0, BorderWidth = 1, BorderAlpha = 0.25, Font = "Bahnschrift" },
        new() { Name = "Мягкий", Corner = 36, Blur = 10, Dark = false, Scale = 1.1, BorderWidth = 0, BorderAlpha = 0.44, Font = "Calibri" },
        new() { Name = "Неон", Corner = 28, Blur = 4, Dark = true, Scale = 1.0, BorderWidth = 2, BorderAlpha = 0.9, Font = "Bahnschrift" },
        new() { Name = "Строгий", Corner = 6, Blur = 8, Dark = true, Scale = 0.9, BorderWidth = 1, BorderAlpha = 0.3, Font = "Consolas" },
    };
}

public class AppSettings
{
    public int Blur { get; set; } = 6;              // сила размытия фона, 0..12
    public double Corner { get; set; } = 22;        // скругление углов, 0..36
    public int RefreshMs { get; set; } = 66;        // как часто обновлять фон стекла, миллисекунд (0 = не обновлять)
    public bool ShowInScreenshots { get; set; }     // виджеты видны на скриншотах и записи экрана (медленнее)
    public int Ver { get; set; }                    // версия формата настроек
    public bool Dark { get; set; }                  // тёмное стекло вместо светлого
    public bool FirstRunDone { get; set; }
    public double Scale { get; set; } = 1.0;        // размер виджетов, 0.7..1.6
    public double BorderWidth { get; set; } = 1.0;  // толщина рамки, 0..4
    public double BorderAlpha { get; set; } = 0.44; // яркость рамки, 0.1..1
    public string Font { get; set; } = "Segoe UI";  // шрифт виджетов
    public List<StylePreset> Styles { get; set; } = new();   // свои сохранённые стили
    public Dictionary<string, WidgetConfig> Widgets { get; set; } = new();

    public WidgetConfig Get(string id)
    {
        if (!Widgets.TryGetValue(id, out var c)) { c = new WidgetConfig(); Widgets[id] = c; }
        return c;
    }

    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Widgets");
    static readonly string FilePath = Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings { Ver = 2 };
                if (loaded.Ver < 2) { loaded.RefreshMs = 66; loaded.Ver = 2; } // новая частота фона по умолчанию
                return loaded;
            }
        }
        catch { }
        return new AppSettings { Ver = 2 };
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}
