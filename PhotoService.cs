using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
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
    // Главные цвета картинки: до n самых заметных оттенков (серые и почти чёрные пиксели не считаются).
    // Если картинка серая, возвращает один средний цвет.
    public static List<Color> Dominants(BitmapSource src, int n)
    {
        var res = new List<Color>();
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
            int cnt = 0;
            for (int i = 0; i < px.Length; i += 4)
            {
                if (px[i + 3] < 128) continue;
                byte b = px[i], g = px[i + 1], r = px[i + 2];
                tr += r; tg += g; tb += b; cnt++;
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
            if (cnt == 0) return res;
            var order = Enumerable.Range(0, 12).OrderByDescending(k => ws[k]).ToList();
            double top = ws[order[0]];
            if (top < 1.0)
            {
                res.Add(Color.FromRgb((byte)(tr / cnt), (byte)(tg / cnt), (byte)(tb / cnt)));
                return res;
            }
            foreach (var k in order)
            {
                if (res.Count >= n || ws[k] < 1.0 || ws[k] < top * 0.25) break;
                res.Add(Color.FromRgb((byte)(rs[k] / ws[k]), (byte)(gs[k] / ws[k]), (byte)(bs[k] / ws[k])));
            }
        }
        catch (Exception ex)
        {
            Log.Once("главные цвета картинки: " + ex.Message);
        }
        return res;
    }

    public static Color? Dominant(BitmapSource src)
    {
        var l = Dominants(src, 1);
        return l.Count > 0 ? l[0] : null;
    }
}

// Фото берём из Wikimedia Commons (раздел "Избранные изображения"): бесплатно, без ключей и регистрации,
// сервис доступен почти везде. Поиска по цвету там нет, поэтому ищем по слову, которое подходит цвету
// (синий: небо, море; зелёный: лес, луг), считаем цвет каждого фото сами и берём самые близкие.
static class Photos
{
    // Id = номер страницы на Commons; Photographer = автор и лицензия (по правилам Commons подпись обязательна).
    public sealed record Candidate(long Id, string Thumb, string Large, string Photographer);

    static readonly string Dir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Widgets", "photos");

    static readonly Dictionary<long, List<Color>> Known = new();   // уже посчитанные главные цвета фото

    static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    static double Dist(Color a, Color b)
    {
        double dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        return Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    // Подбирает английские слова для поиска по тону цвета.
    static string[] WordsFor(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
        if (d < 0.12)
            return max > 0.7 ? new[] { "mist", "snow", "fog", "clouds" }
                 : max < 0.3 ? new[] { "night", "dark forest", "moon" }
                 : new[] { "rocks", "stone", "cloudy sky" };
        double hue = max == r ? ((g - b) / d) % 6 : max == g ? (b - r) / d + 2 : (r - g) / d + 4;
        hue *= 60;
        if (hue < 0) hue += 360;
        if (hue < 15 || hue >= 345) return new[] { "sunset", "red sky", "poppy" };
        if (hue < 45) return new[] { "autumn", "sunrise", "desert" };
        if (hue < 70) return new[] { "wheat field", "sunflower", "golden light" };
        if (hue < 160) return new[] { "forest", "meadow", "green valley" };
        if (hue < 200) return new[] { "turquoise sea", "lake", "glacier" };
        if (hue < 255) return new[] { "blue sky", "ocean", "mountains" };
        if (hue < 300) return new[] { "lavender", "twilight", "purple sky" };
        return new[] { "cherry blossom", "pink sky", "flowers" };
    }

    static string Clean(string html)
    {
        var t = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]+>", " "));
        t = Regex.Replace(t, @"\s+", " ").Trim();
        return t.Length > 40 ? t.Substring(0, 40).TrimEnd() + "…" : t;
    }

    // Один поисковый запрос к Commons. Добавляет найденные jpeg в список (без повторов).
    static async Task<int> Query(string search, int offset, List<(long Id, string Large, string Credit)> into)
    {
        string url = "https://commons.wikimedia.org/w/api.php?action=query&format=json&generator=search&gsrnamespace=6"
                   + "&gsrsearch=" + Uri.EscapeDataString(search) + "&gsrlimit=30&gsroffset=" + offset
                   + "&prop=imageinfo&iiprop=url%7Cextmetadata&iiurlwidth=960&iiextmetadatafilter=Artist%7CLicenseShortName";
        using var doc = await Net.GetJson(url);
        if (!doc.RootElement.TryGetProperty("query", out var q) || !q.TryGetProperty("pages", out var pages)) return 0;
        int added = 0;
        foreach (var prop in pages.EnumerateObject())
        {
            var pg = prop.Value;
            if (!pg.TryGetProperty("pageid", out var pid) || !pg.TryGetProperty("imageinfo", out var iis) || iis.GetArrayLength() == 0) continue;
            long id = pid.GetInt64();
            var ii = iis[0];
            string large = Str(ii, "thumburl");
            if (!large.Contains("/960px-") || into.Any(x => x.Id == id)) continue;   // нужен стандартный размер превью
            string artist = "", license = "";
            if (ii.TryGetProperty("extmetadata", out var md))
            {
                if (md.TryGetProperty("Artist", out var a)) artist = Clean(Str(a, "value"));
                if (md.TryGetProperty("LicenseShortName", out var l)) license = Clean(Str(l, "value"));
            }
            string credit = artist.Length == 0 ? "автор не указан" : artist;
            if (license.Length > 0) credit += " (" + license + ")";
            into.Add((id, large, credit));
            added++;
        }
        return added;
    }

    static string Resize(string large, int width) => large.Replace("/960px-", "/" + width + "px-");

    // Ищет фото под один или несколько цветов, считает у каждого фото главные цвета и возвращает 12 лучших.
    // all = false: фото должно быть близко хотя бы к одному из цветов; true: сразу ко всем (строже).
    public static async Task<List<Candidate>> Search(IReadOnlyList<Color> targets, bool all)
    {
        var found = new List<(long Id, string Large, string Credit)>();
        if (targets.Count == 0) return new List<Candidate>();

        // по слову для каждого цвета, плюс ещё одно запасное
        var words = new List<string>();
        foreach (var t in targets) words.Add(WordsFor(t).OrderBy(_ => Random.Shared.Next()).First());
        words.Add(WordsFor(targets[0]).OrderBy(_ => Random.Shared.Next()).Last());
        foreach (var word in words.Distinct().Take(4))
        {
            string q = "incategory:\"Featured pictures on Wikimedia Commons\" " + word + " filemime:image/jpeg";
            int added = await Query(q, Random.Shared.Next(0, 3) * 20, found);
            if (added == 0) await Query(q, 0, found);
        }

        var gate = new SemaphoreSlim(6);
        var tasks = found.Select(async it =>
        {
            lock (Known) { if (Known.ContainsKey(it.Id)) return; }
            await gate.WaitAsync();
            try
            {
                var bytes = await Net.GetBytes(Resize(it.Large, 120));
                var cols = Palette.Dominants(Decode(bytes, 120), 3);
                if (cols.Count > 0) lock (Known) Known[it.Id] = cols;
            }
            catch (Exception ex) { Log.Once("фото (цвет): " + ex.Message); }
            finally { gate.Release(); }
        }).ToList();
        await Task.WhenAll(tasks);

        var ranked = new List<(long Id, string Large, string Credit, double D)>();
        lock (Known)
            foreach (var it in found)
            {
                if (!Known.TryGetValue(it.Id, out var pc)) continue;
                // для каждого нужного цвета: насколько близок ближайший из цветов фото
                var per = targets.Select(t => pc.Min(c => Dist(c, t))).ToList();
                ranked.Add((it.Id, it.Large, it.Credit, all ? per.Sum() : per.Min()));
            }
        return ranked.OrderBy(x => x.D).Take(12)
            .Select(x => new Candidate(x.Id, Resize(x.Large, 330), x.Large, x.Credit))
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

    // Хранит последние 30 скачанных фото и всё, что сейчас лежит в виджете; остальные удаляет, чтобы папка не росла.
    public static void Cleanup(IEnumerable<string> keep)
    {
        try
        {
            var keepSet = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase);
            foreach (var f in new DirectoryInfo(Dir).GetFiles("*.jpg").OrderByDescending(f => f.LastWriteTime).Skip(30))
                if (!keepSet.Contains(f.FullName)) f.Delete();
        }
        catch { }
    }

    public static BitmapImage? LoadLocal(string path)
    {
        try { return Decode(File.ReadAllBytes(path), 900); }
        catch (Exception ex) { Log.Once("фото: не открыть файл: " + ex.Message); return null; }
    }
}
