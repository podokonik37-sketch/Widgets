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
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Widgets/0.5");
        return c;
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
