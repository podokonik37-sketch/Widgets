using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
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

            return Dominant(bi);
        }
        catch (Exception ex)
        {
            Log.Once("цвет обоев: " + ex.Message);
            return null;
        }
    }
    // Самый "цветной" оттенок картинки. Серые и почти чёрные пиксели не считаются; если картинка серая, берём средний цвет.
    public static Color? Dominant(BitmapSource src)
    {
        try
        {
            var fc = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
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
            Log.Once("главный цвет картинки: " + ex.Message);
            return null;
        }
    }
}

// Фото берём из Lorem Picsum (picsum.photos): бесплатно, без ключей и регистрации, снимки с Unsplash.
// Поиска по цвету там нет, поэтому цвет каждого фото считаем сами и выбираем самые близкие к нужному.
static class Photos
{
    public sealed record Candidate(long Id, string Thumb, string Large, string Photographer);

    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Widgets", "photos");

    static readonly Dictionary<long, Color> Known = new();   // уже посчитанные главные цвета фото

    static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    static double Dist(Color a, Color b)
    {
        double dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    // Берёт случайную страницу каталога, считает цвет у 40 фото и возвращает 12 самых близких к нужному цвету.
    public static async Task<List<Candidate>> Search(Color target)
    {
        int page = Random.Shared.Next(1, 11);
        var items = new List<(long Id, string Author)>();
        using (var doc = await Net.GetJson("https://picsum.photos/v2/list?page=" + page + "&limit=40"))
        {
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return new List<Candidate>();
            foreach (var e in doc.RootElement.EnumerateArray())
                if (long.TryParse(Str(e, "id"), out var id)) items.Add((id, Str(e, "author")));
        }

        var gate = new SemaphoreSlim(8);
        var tasks = items.Select(async it =>
        {
            lock (Known) { if (Known.ContainsKey(it.Id)) return; }
            await gate.WaitAsync();
            try
            {
                var bytes = await Net.GetBytes("https://picsum.photos/id/" + it.Id + "/96/64");
                var col = Palette.Dominant(Decode(bytes, 96));
                if (col != null) lock (Known) Known[it.Id] = col.Value;
            }
            catch (Exception ex) { Log.Once("фото (цвет): " + ex.Message); }
            finally { gate.Release(); }
        }).ToList();
        await Task.WhenAll(tasks);

        var ranked = new List<(long Id, string Author, double D)>();
        lock (Known)
            foreach (var it in items)
                if (Known.TryGetValue(it.Id, out var c)) ranked.Add((it.Id, it.Author, Dist(c, target)));
        return ranked.OrderBy(x => x.D).Take(12)
            .Select(x => new Candidate(x.Id,
                "https://picsum.photos/id/" + x.Id + "/300/200",
                "https://picsum.photos/id/" + x.Id + "/900/600",
                x.Author))
            .ToList();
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
