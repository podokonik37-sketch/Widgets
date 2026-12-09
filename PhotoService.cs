using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Widgets;

// Откуда берём главный цвет: из обоев рабочего стола или из акцентного цвета Windows.
static class Palette
{
    public static Color Accent()
    {
        try
        {
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "ColorizationColor", null) is int v)
            {
                uint u = unchecked((uint)v);
                return Color.FromRgb((byte)(u >> 16), (byte)(u >> 8), (byte)u);
            }
        }
        catch { }
        return Color.FromRgb(0x4C, 0x7B, 0xFF);
    }

    // Самый "цветной" оттенок обоев. Серые и почти чёрные пиксели не считаются; если обои совсем серые, берём средний цвет.
    public static Color? Wallpaper()
    {
        try
        {
            string? path = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", null) as string;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                    @"Microsoft\Windows\Themes\TranscodedWallpaper");
            if (!File.Exists(path)) return null;

            var bi = new BitmapImage();
            bi.BeginInit();
            bi.UriSource = new Uri(path);
            bi.DecodePixelWidth = 64;
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.EndInit();
            bi.Freeze();

            var fc = new FormatConvertedBitmap(bi, PixelFormats.Bgra32, null, 0);
            int w = fc.PixelWidth, h = fc.PixelHeight;
            var px = new byte[w * h * 4];
            fc.CopyPixels(px, w * 4, 0);

            var ws = new double[12];
            var rs = new double[12];
            var gs = new double[12];
            var bs = new double[12];
            double tr = 0, tg = 0, tb = 0;
            int n = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] < 128) continue;
                byte b = px[i], g = px[i + 1], r = px[i + 2];
                tr += r; tg += g; tb += b; n++;
                double rf = r / 255.0, gf = g / 255.0, bf = b / 255.0;
                double max = Math.Max(rf, Math.Max(gf, bf)), min = Math.Min(rf, Math.Min(gf, bf));
                double d = max - min;
                if (d < 0.08 || max < 0.15) continue;
                double hue = max == rf ? ((gf - bf) / d) % 6 : max == gf ? (bf - rf) / d + 2 : (rf - gf) / d + 4;
                hue *= 60;
                if (hue < 0) hue += 360;
                double wgt = d / max * max;
                int bin = (int)(hue / 30) % 12;
                ws[bin] += wgt; rs[bin] += r * wgt; gs[bin] += g * wgt; bs[bin] += b * wgt;
            }
            if (n == 0) return null;
            int best = 0;
            for (int k = 1; k < 12; k++) if (ws[k] > ws[best]) best = k;
            if (ws[best] < 1.0) return Color.FromRgb((byte)(tr / n), (byte)(tg / n), (byte)(tb / n));
            return Color.FromRgb((byte)(rs[best] / ws[best]), (byte)(gs[best] / ws[best]), (byte)(bs[best] / ws[best]));
        }
        catch (Exception ex)
        {
            Log.Once("цвет обоев: " + ex.Message);
            return null;
        }
    }
}

// Поиск фото на Pexels по цвету и темe, скачивание в папку %AppData%\Widgets\photos.
static class Photos
{
    public sealed record Candidate(long Id, string Thumb, string Large, string Photographer);

    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Widgets", "photos");

    static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    public static async Task<List<Candidate>> Search(string key, string query, Color color)
    {
        string hex = color.R.ToString("x2") + color.G.ToString("x2") + color.B.ToString("x2");
        var list = await Query(key, query, "&color=%23" + hex);
        if (list.Count < 3)   // по цвету мало, добавим просто по теме
            foreach (var c in await Query(key, query, ""))
                if (!list.Any(x => x.Id == c.Id)) list.Add(c);
        for (int i = list.Count - 1; i > 0; i--)   // перемешиваем, чтобы варианты менялись
        {
            int j = Random.Shared.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
        return list;
    }

    static async Task<List<Candidate>> Query(string key, string query, string extra)
    {
        string url = "https://api.pexels.com/v1/search?query=" + Uri.EscapeDataString(query) + extra + "&orientation=landscape&per_page=24";
        using var doc = await Net.GetJsonAuth(url, key);
        var list = new List<Candidate>();
        if (!doc.RootElement.TryGetProperty("photos", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var p in arr.EnumerateArray())
        {
            if (!p.TryGetProperty("src", out var src) || !p.TryGetProperty("id", out var id)) continue;
            list.Add(new Candidate(id.GetInt64(), Str(src, "medium"), Str(src, "large"), Str(p, "photographer")));
        }
        return list;
    }

    static BitmapImage Decode(byte[] bytes, int width)
    {
        var bi = new BitmapImage();
        using var ms = new MemoryStream(bytes);
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.DecodePixelWidth = width;
        bi.StreamSource = ms;
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    public static async Task<BitmapImage> Thumb(Candidate c) => Decode(await Net.GetBytes(c.Thumb), 400);

    // Скачивает фото (если его ещё нет) и возвращает путь к файлу.
    public static async Task<string> Download(Candidate c)
    {
        Directory.CreateDirectory(Dir);
        string path = Path.Combine(Dir, c.Id + ".jpg");
        if (!File.Exists(path)) File.WriteAllBytes(path, await Net.GetBytes(c.Large));
        File.SetLastWriteTime(path, DateTime.Now);
        return path;
    }

    // Хранит последние 30 фото, остальные удаляет, чтобы папка не росла.
    public static void Cleanup(string keep)
    {
        try
        {
            foreach (var f in new DirectoryInfo(Dir).GetFiles("*.jpg").OrderByDescending(f => f.LastWriteTime).Skip(30))
                if (!string.Equals(f.FullName, keep, StringComparison.OrdinalIgnoreCase)) f.Delete();
        }
        catch { }
    }

    public static BitmapImage? LoadLocal(string path)
    {
        try { return Decode(File.ReadAllBytes(path), 900); }
        catch (Exception ex) { Log.Once("фото: не открыть файл: " + ex.Message); return null; }
    }
}
