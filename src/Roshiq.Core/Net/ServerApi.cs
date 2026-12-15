using System.Net.Http;

namespace Roshiq.Core.Net;

/// <summary>
/// 0.45: свой сервер ROSHIQ (api.roshiq.ru, Selectel). Если он не отвечает — запасной адрес на Cloudflare,
/// после сбоя 10 минут сразу идём на запасной. Пути (/explain, /ping, /contest…) у обоих адресов одинаковые.
/// </summary>
public static class ServerApi
{
    public const string Primary = "https://api.roshiq.ru";
    public const string Fallback = "https://roshiq-ai.baramobatare.workers.dev";
    private static long _primaryDownUntil;

    private static bool PrimaryDown => Environment.TickCount64 < Interlocked.Read(ref _primaryDownUntil);
    private static string[] Order => PrimaryDown ? new[] { Fallback, Primary } : new[] { Primary, Fallback };

    /// <summary>
    /// Отправляет запрос на основной адрес, при сетевой ошибке или если сервер не отвечает (502–504 не от ROSHIQ) — на запасной.
    /// <paramref name="make"/> создаёт новый запрос для полного адреса (запрос нельзя отправить дважды).
    /// </summary>
    public static async Task<(HttpResponseMessage Response, string Url)> SendAsync(HttpClient http, Func<string, HttpRequestMessage> make,
        string path, CancellationToken ct = default, Func<HttpClient, Task<bool>>? acceptFallback = null)
    {
        var order = Order;
        for (int i = 0; ; i++)
        {
            var url = order[i] + path;
            bool last = i == order.Length - 1;
            try
            {
                if (order[i] == Fallback && acceptFallback != null && !await acceptFallback(http).ConfigureAwait(false))
                    throw new HttpRequestException("Contest dates differ on the fallback server.");
                using var req = make(url);
                var res = await http.SendAsync(req, ct).ConfigureAwait(false);
                if (!last && IsDown(res)) { MarkDown(order[i]); res.Dispose(); continue; }
                if (order[i] == Primary) Interlocked.Exchange(ref _primaryDownUntil, 0);
                return (res, url);
            }
            catch (Exception ex) when (!last && !ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException)
            {
                MarkDown(order[i]);
            }
        }
    }

    /// <summary>502–504 без JSON — это прокси (Caddy/Cloudflare), а не ответ ROSHIQ: сам сервер лежит.
    /// Ошибки ROSHIQ (например, «ИИ недоступен») приходят в JSON и обрабатываются вызывающим кодом.</summary>
    private static bool IsDown(HttpResponseMessage res) =>
        (int)res.StatusCode is 502 or 503 or 504 && res.Content.Headers.ContentType?.MediaType != "application/json";

    private static void MarkDown(string baseUrl)
    {
        if (baseUrl == Primary) Interlocked.Exchange(ref _primaryDownUntil, Environment.TickCount64 + 10 * 60_000);
    }
}
