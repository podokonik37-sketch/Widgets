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
    public Dictionary<string, string> Data { get; set; } = new();   // свои данные виджета (заметки, задачи, дата)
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
