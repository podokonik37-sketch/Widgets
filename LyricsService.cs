using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Widgets;

public sealed record LyricLine(double Time, string Text);

// Lines != null: есть текст с отметками времени. Instrumental: песня без слов. иначе: есть только текст без времени.
public sealed record LyricsResult(List<LyricLine>? Lines, bool Instrumental);

// Ищет тексты песен с отметками времени в бесплатной базе LRCLIB (lrclib.net, без ключей и регистрации).
static class Lyrics
{
    static readonly Dictionary<string, LyricsResult?> Cache = new();
    static readonly List<string> Order = new();

    public static async Task<LyricsResult?> Find(string artist, string title, double duration)
    {
        string key = artist + "|" + title;
        lock (Cache) { if (Cache.TryGetValue(key, out var hit)) return hit; }

        LyricsResult? res;
        try
        {
            res = await Get(artist, title, duration);
            if (res == null)
            {
                string ca = CleanArtist(artist), ct = CleanTitle(title);
                if (ca != artist || ct != title) res = await Get(ca, ct, duration);
                res ??= await Search(CleanArtist(artist) + " " + CleanTitle(title), duration);
            }
        }
        catch (Exception ex)
        {
            Log.Once("текст песни: " + ex.Message);
            return null; // сбой сети не запоминаем, в следующий раз попробуем снова
        }

        lock (Cache)
        {
            Cache[key] = res;
            Order.Add(key);
            if (Order.Count > 30) { Cache.Remove(Order[0]); Order.RemoveAt(0); }
        }
        return res;
    }

    static async Task<LyricsResult?> Get(string artist, string title, double duration)
    {
        string url = "https://lrclib.net/api/get?artist_name=" + Uri.EscapeDataString(artist)
                   + "&track_name=" + Uri.EscapeDataString(title);
        if (duration > 0) url += "&duration=" + (int)Math.Round(duration);
        using var doc = await Net.GetJsonOrNull(url);
        return doc == null ? null : Parse(doc.RootElement);
    }

    static async Task<LyricsResult?> Search(string query, double duration)
    {
        using var doc = await Net.GetJsonOrNull("https://lrclib.net/api/search?q=" + Uri.EscapeDataString(query));
        if (doc == null || doc.RootElement.ValueKind != JsonValueKind.Array) return null;
        LyricsResult? best = null;
        double bestDiff = double.MaxValue;
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            var r = Parse(e);
            if (r?.Lines == null) continue;
            double d = 0;
            if (duration > 0 && e.TryGetProperty("duration", out var dd) && dd.ValueKind == JsonValueKind.Number)
                d = Math.Abs(dd.GetDouble() - duration);
            if (d < bestDiff) { bestDiff = d; best = r; }
        }
        return bestDiff <= 8 ? best : null; // слишком другая длина: скорее всего другая версия песни
    }

    static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static LyricsResult? Parse(JsonElement e)
    {
        var synced = Str(e, "syncedLyrics");
        if (!string.IsNullOrWhiteSpace(synced))
        {
            var lines = ParseLrc(synced);
            if (lines.Count > 0) return new LyricsResult(lines, false);
        }
        if (e.TryGetProperty("instrumental", out var i) && i.ValueKind == JsonValueKind.True)
            return new LyricsResult(null, true);
        if (!string.IsNullOrWhiteSpace(Str(e, "plainLyrics"))) return new LyricsResult(null, false);
        return null;
    }

    static readonly Regex Tag = new(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]", RegexOptions.Compiled);

    static List<LyricLine> ParseLrc(string lrc)
    {
        var list = new List<LyricLine>();
        foreach (var raw in lrc.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            var ms = Tag.Matches(line);
            if (ms.Count == 0) continue;
            string text = Tag.Replace(line, "").Trim();
            foreach (Match m in ms)
            {
                double t = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) * 60
                         + int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
                if (m.Groups[3].Success)
                {
                    string f = m.Groups[3].Value;
                    t += int.Parse(f, CultureInfo.InvariantCulture) / Math.Pow(10, f.Length);
                }
                list.Add(new LyricLine(t, text));
            }
        }
        list.Sort((a, b) => a.Time.CompareTo(b.Time));
        return list;
    }

    // "Song (Remastered)" и "Song - Live" ищутся хуже, чем просто "Song".
    static string CleanTitle(string t)
    {
        t = Regex.Replace(t, @"\s*[\(\[].*?[\)\]]", "");
        int d = t.IndexOf(" - ", StringComparison.Ordinal);
        if (d > 0) t = t.Substring(0, d);
        return t.Trim();
    }

    // Из "Artist1, Artist2" берём первого.
    static string CleanArtist(string a)
    {
        foreach (var sep in new[] { ", ", "; ", " & ", " feat." })
        {
            int i = a.IndexOf(sep, StringComparison.OrdinalIgnoreCase);
            if (i > 0) a = a.Substring(0, i);
        }
        return a.Trim();
    }
}
