using System.Net.Http;
using System.Text;
using System.Text.Json;
using Roshiq.Core.Diagnostics;

namespace Roshiq.App.Services;

/// <summary>Ачивка конкурса и прогресс по ней (проверено сервером по матчам OpenDota).</summary>
public sealed record ContestItem(string Id, int Progress, int Target, bool Done);

/// <summary>Ответ проверки: сколько собрано, сколько матчей проверено, участник ли игрок, и все ачивки.</summary>
public sealed record ContestStatus(DateTime StartUtc, DateTime EndUtc, int Prize, bool Registered, int Matches, int Unparsed, int Pending,
    int Done, int Total, bool Completed, IReadOnlyList<ContestItem> Items);

/// <summary>
/// 0.43: конкурс ачивок. Ачивки проверяет сервер ROSHIQ по публичным матчам OpenDota за даты конкурса, а не по файлу
/// на компьютере, поэтому подделать их нельзя. Отправляется только по кнопке: Steam-аккаунт (номер, как на OpenDota)
/// и, если указан, ник в Telegram для связи с победителем.
/// </summary>
public static class ContestClient
{
    /// <summary>0.44: последний удачный ответ проверки — для строки конкурса на карточке «Итоги года».</summary>
    public static ContestStatus? Last { get; private set; }

    public const string Endpoint = "https://roshiq-ai.baramobatare.workers.dev/contest/check";
    public const string SummaryUrl = "https://roshiq-ai.baramobatare.workers.dev/contest";
    public const string RulesUrl = "https://baramobatare-hash.github.io/ROSHIQ/contest.html";

    /// <summary>
    /// 0.44: публичный счётчик конкурса (без ников и аккаунтов): участники с ником, собравшие все 10, и все, кто проверял прогресс.
    /// null — сервер недоступен.
    /// </summary>
    public static async Task<(int Participants, int Completed, int Checked)?> GetSummaryAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var json = await http.GetStringAsync(SummaryUrl).ConfigureAwait(false);
            NetworkLog.Record("GET", SummaryUrl, "OK (счётчик конкурса)");
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            int I(string n) => r.TryGetProperty(n, out var v) && v.TryGetInt32(out var x) ? x : 0;
            return (I("participants"), I("completed"), I("checked"));
        }
        catch (Exception ex)
        {
            NetworkLog.Record("GET", SummaryUrl, "ошибка: " + ex.Message);
            return null;
        }
    }

    /// <summary>(статус, null) или (null, текст ошибки от сервера / null — сеть).</summary>
    public static async Task<(ContestStatus? Status, string? Error, DateTime? StartsUtc)> CheckAsync(long account, string? contact, string version)
    {
        try
        {
            var body = JsonSerializer.Serialize(new { account, contact = string.IsNullOrWhiteSpace(contact) ? null : contact.Trim(), v = version });
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            req.Headers.Add("X-Roshiq-Client", "desktop/" + version);
            using var res = await http.SendAsync(req).ConfigureAwait(false);
            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            NetworkLog.Record("POST", Endpoint, ((int)res.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture) + " (конкурс ачивок)");
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            if (r.TryGetProperty("error", out var err))
            {
                DateTime? starts = r.TryGetProperty("start", out var st) && st.TryGetInt64(out var s) ? DateTimeOffset.FromUnixTimeSeconds(s).UtcDateTime : null;
                return (null, err.GetString(), starts);
            }
            var items = new List<ContestItem>();
            foreach (var it in r.GetProperty("items").EnumerateArray())
                items.Add(new ContestItem(it.GetProperty("id").GetString() ?? "", it.GetProperty("progress").GetInt32(),
                    it.GetProperty("target").GetInt32(), it.GetProperty("done").GetBoolean()));
            DateTime T(string name) => DateTimeOffset.FromUnixTimeSeconds(r.GetProperty(name).GetInt64()).UtcDateTime;
            return (Last = new ContestStatus(T("start"), T("end"), r.GetProperty("prize").GetInt32(), r.GetProperty("registered").GetBoolean(),
                r.GetProperty("matches").GetInt32(), r.GetProperty("unparsed").GetInt32(), r.GetProperty("pending").GetInt32(),
                r.GetProperty("done").GetInt32(), r.GetProperty("total").GetInt32(), r.GetProperty("completed").GetBoolean(), items), null, null);
        }
        catch (Exception ex)
        {
            NetworkLog.Record("POST", Endpoint, "ошибка: " + ex.Message);
            Log.Warn("Конкурс: проверка не удалась: " + ex.Message);
            return (null, null, null);
        }
    }
}
