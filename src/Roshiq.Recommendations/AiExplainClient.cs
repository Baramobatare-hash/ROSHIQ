using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Models;

namespace Roshiq.Recommendations;

/// <summary>
/// 0.26.0: ИИ-объяснение ошибок матча. Модель не ставится на компьютер: факты разбора уходят на сервер ROSHIQ
/// (Cloudflare Workers AI), ответ — короткий текст. Ключей в программе нет.
/// </summary>
public sealed class AiExplainClient
{
    public const string Endpoint = Roshiq.Core.Net.ServerApi.Primary + "/explain";
    /// <summary>Тело запроса без \u-экранирования кириллицы: в несколько раз короче (сервер ограничивает размер).</summary>
    private static readonly JsonSerializerOptions BodyJson = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly HttpClient _http;
    private readonly string _client;

    public AiExplainClient(string appVersion, HttpMessageHandler? handler = null)
    {
        _http = handler != null ? new HttpClient(handler) : new HttpClient();
        _http.Timeout = TimeSpan.FromSeconds(60);
        _client = "desktop/" + appVersion;
    }

    /// <summary>Текст объяснения или (null, причина) — причина уже готова для показа.</summary>
    /// <param name="od">0.26.1: урезанная копия матча OpenDota (MatchSlice) — из неё сервер считает подробные факты.</param>
    /// <param name="slot">Слот игрока в матче (player_slot), если известен.</param>
    /// <param name="coach">0.33.0: выжимка истории игрока (<see cref="CoachContext.Build"/>) — сервер разбирает матч как личный тренер.</param>
    /// <param name="fresh">0.33.2: «Разобрать заново» — сервер не берёт прошлый ответ из кэша и пишет новый.</param>
    public async Task<(string? Text, string? Error)> ExplainAsync(MatchReview review, IReadOnlyDictionary<string, object?> facts,
        Language lang, CancellationToken ct = default, System.Text.Json.Nodes.JsonObject? od = null, int? slot = null,
        IReadOnlyDictionary<string, object?>? coach = null, bool fresh = false)
    {
        var payload = new System.Text.Json.Nodes.JsonObject
        {
            ["match"] = review.MatchId,
            ["lang"] = lang == Language.English ? "en" : "ru",
            ["facts"] = JsonSerializer.SerializeToNode(facts),
        };
        if (slot is int s) payload["slot"] = s;
        if (od != null) payload["od"] = od;
        if (coach is { Count: > 0 }) payload["coach"] = JsonSerializer.SerializeToNode(coach);
        if (fresh) payload["fresh"] = true;
        var body = payload.ToJsonString(BodyJson);
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                var (res, url) = await Roshiq.Core.Net.ServerApi.SendAsync(_http, u =>
                {
                    var req = new HttpRequestMessage(HttpMethod.Post, u) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                    req.Headers.Add("X-Roshiq-Client", _client);
                    return req;
                }, "/explain", ct).ConfigureAwait(false);
                using var resGuard = res;
                var json = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                NetworkLog.Record("POST", url, ((int)res.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture) + " (ИИ-объяснение матча)");
                string? text = null, error = null;
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    if (doc.RootElement.TryGetProperty("text", out var t)) text = t.GetString();
                    if (doc.RootElement.TryGetProperty("error", out var e)) error = e.GetString();
                }
                catch (JsonException) { }
                if (res.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(text)) return (text!.Trim(), null);
                // сервер пишет ошибки по-русски — в английском интерфейсе показываем свои
                if (lang == Language.English) error = null;
                if (res.StatusCode == HttpStatusCode.TooManyRequests) return (null, error ?? Loc("ai_err_limit", lang));
                if ((int)res.StatusCode >= 500 && attempt == 0) { await Task.Delay(1500, ct).ConfigureAwait(false); continue; }
                return (null, error ?? Loc("ai_err_down", lang));
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
            {
                NetworkLog.Record("POST", Endpoint, "ошибка: " + ex.Message);
                if (attempt == 0) { await Task.Delay(1500, ct).ConfigureAwait(false); continue; }
                return (null, Loc("ai_err_net", lang));
            }
        }
        return (null, Loc("ai_err_down", lang));
    }

    private static string Loc(string key, Language lang) => key switch
    {
        "ai_err_limit" => lang == Language.English ? "The daily AI limit is used up. Try tomorrow." : "Дневной лимит ИИ исчерпан. Попробуйте завтра.",
        "ai_err_net" => lang == Language.English ? "Couldn't reach the AI. Check your internet connection and try again." : "Не удалось связаться с ИИ. Проверьте интернет и попробуйте ещё раз.",
        _ => lang == Language.English ? "The AI is unavailable right now. Try later." : "ИИ сейчас недоступен. Попробуйте позже.",
    };
}
