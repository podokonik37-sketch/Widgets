using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace Widgets;

// Один общий HTTP-клиент для всех виджетов с интернетом.
static class Net
{
    static readonly HttpClient Http = Create();

    static HttpClient Create()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Widgets/0.9 (https://github.com/podokonik37-sketch/Widgets)");
        return c;
    }

    // JSON с ключом доступа в заголовке Authorization (так работает Pexels).
    public static async Task<JsonDocument> GetJsonAuth(string url, string key)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.TryAddWithoutValidation("Authorization", key);
        using var resp = await Http.SendAsync(req);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text);
    }

    public static Task<byte[]> GetBytes(string url) => Http.GetByteArrayAsync(url);

    // То же, но "не найдено" (404) даёт null вместо ошибки.
    public static async Task<JsonDocument?> GetJsonOrNull(string url)
    {
        using var resp = await Http.GetAsync(url);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text);
    }

    // Скачивает JSON. Вызывающий должен освободить результат (using).
    public static async Task<JsonDocument> GetJson(string url)
    {
        using var resp = await Http.GetAsync(url);
        resp.EnsureSuccessStatusCode();
        var text = await resp.Content.ReadAsStringAsync();
        return JsonDocument.Parse(text);
    }
}
