using System.Net.Http;
using System.Text;
using System.Text.Json;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Localization;
using Roshiq.Core.Settings;
using Roshiq.Data;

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

    public const string Endpoint = Roshiq.Core.Net.ServerApi.Primary + "/contest/check";
    public const string SummaryUrl = Roshiq.Core.Net.ServerApi.Primary + "/contest";
    public const string RulesUrl = "https://roshiq.ru/contest.html";

    /// <summary>
    /// 0.44: публичный счётчик конкурса (без ников и аккаунтов): участники с ником, собравшие все 10, и все, кто проверял прогресс.
    /// null — сервер недоступен.
    /// </summary>
    public static async Task<(int Participants, int Completed, int Checked)?> GetSummaryAsync()
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var (res, url) = await Roshiq.Core.Net.ServerApi.SendAsync(http, u => new HttpRequestMessage(HttpMethod.Get, u), "/contest").ConfigureAwait(false);
            using var resGuard = res;
            res.EnsureSuccessStatusCode();
            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            NetworkLog.Record("GET", url, "OK (счётчик конкурса)");
            using var doc = JsonDocument.Parse(json);
            var r = doc.RootElement;
            int I(string n) => r.TryGetProperty(n, out var v) && v.TryGetInt32(out var x) ? x : 0;
            if (!CurrentPeriod(r)) return null;
            return (I("participants"), I("completed"), I("checked"));
        }
        catch (Exception ex)
        {
            NetworkLog.Record("GET", SummaryUrl, "ошибка: " + ex.Message);
            return null;
        }
    }

    // ---------------------------------------------------------------- 0.44.1: факты матчей с компьютера игрока

    private static readonly long StartUnix = new DateTimeOffset(2026, 12, 15, 15, 0, 0, TimeSpan.FromHours(3)).ToUnixTimeSeconds();
    internal static readonly long EndUnix = new DateTimeOffset(2027, 1, 16, 0, 0, 0, TimeSpan.FromHours(3)).ToUnixTimeSeconds();
    private static bool CurrentPeriod(JsonElement summary) =>
        summary.GetProperty("start").GetDateTimeOffset().ToUnixTimeSeconds() == StartUnix &&
        summary.GetProperty("end").GetDateTimeOffset().ToUnixTimeSeconds() == EndUnix;

    private static async Task<bool> CheckFallbackAsync(HttpClient http)
    {
        var url = Roshiq.Core.Net.ServerApi.Fallback + "/contest";
        using var reply = await http.GetAsync(url).ConfigureAwait(false);
        reply.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await reply.Content.ReadAsStringAsync().ConfigureAwait(false));
        NetworkLog.Record("GET", url, "OK (сроки конкурса)");
        return CurrentPeriod(doc.RootElement);
    }

    private const int RapierId = 133;
    /// <summary>Сколько полных матчей грузим за одно нажатие (для «Линия — не кладбище»); остальные — в следующий раз.</summary>
    private const int MaxDetails = 40;
    private static string CacheFile => Path.Combine(AppPaths.Cache, "contest-d10.json");

    /// <summary>
    /// Матчи игрока за время конкурса — одним запросом списка, плюс полные матчи (только разобранные) для смертей до 10:00.
    /// Смерти до 10:00 по разобранному матчу не меняются — храним их в кэше, чтобы не качать повторно.
    /// </summary>
    private static async Task<(List<Dictionary<string, object?>> Games, int Pending)> CollectAsync(long account)
    {
        var key = App.Host.Settings.Current.Data.OpenDotaApiKey;
        string K(string url) => string.IsNullOrWhiteSpace(key) ? url : url + (url.Contains('?') ? "&" : "?") + "api_key=" + Uri.EscapeDataString(key.Trim());
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        int days = (int)Math.Min(60, Math.Ceiling((now - StartUnix) / 86400.0) + 1);
        var fields = new[] { "hero_id", "start_time", "duration", "kills", "deaths", "assists", "last_hits", "purchase_time", "version",
            "item_0", "item_1", "item_2", "item_3", "item_4", "item_5" };
        var listUrl = $"{OpenDotaClient.BaseUrl}/players/{account}/matches?date={days}&" + string.Join("&", fields.Select(f => "project=" + f));

        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Roshiq/0.44");
        string listJson;
        try
        {
            using var r = await http.GetAsync(K(listUrl)).ConfigureAwait(false);
            r.EnsureSuccessStatusCode();
            listJson = await r.Content.ReadAsStringAsync().ConfigureAwait(false);
            NetworkLog.Record("GET", listUrl, "OK (матчи для конкурса)");
        }
        catch (Exception ex)
        {
            NetworkLog.Record("GET", listUrl, "ошибка: " + ex.Message);
            throw;
        }

        var cache = LoadCache();
        var games = new List<Dictionary<string, object?>>();
        int fetched = 0, pending = 0;
        using var doc = JsonDocument.Parse(listJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return (games, 0);
        foreach (var e in doc.RootElement.EnumerateArray())
        {
            long Long(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var x) ? x : 0;
            long id = Long("match_id"), start = Long("start_time");
            int dur = (int)Long("duration");
            if (id <= 0 || start < StartUnix || start >= EndUnix || dur < 600) continue;
            bool radiant = Long("player_slot") < 128;
            bool win = e.TryGetProperty("radiant_win", out var rw) && rw.ValueKind is JsonValueKind.True or JsonValueKind.False && rw.GetBoolean() == radiant;
            bool parsed = e.TryGetProperty("version", out var ver) && ver.ValueKind == JsonValueKind.Number;
            int? bkb = null;
            bool rapier = Enumerable.Range(0, 6).Any(i => Long("item_" + i) == RapierId);
            if (e.TryGetProperty("purchase_time", out var pt) && pt.ValueKind == JsonValueKind.Object)
            {
                if (pt.TryGetProperty("black_king_bar", out var b) && b.ValueKind == JsonValueKind.Number) bkb = b.GetInt32();
                if (pt.TryGetProperty("rapier", out _)) rapier = true;
            }
            int? d10 = null;
            if (parsed)
            {
                if (cache.TryGetValue(id, out var cached)) d10 = cached;
                else if (fetched < MaxDetails)
                {
                    fetched++;
                    try
                    {
                        d10 = await DeathsBefore10Async(http, K($"{OpenDotaClient.BaseUrl}/matches/{id}"), account).ConfigureAwait(false);
                        if (d10 is int v) cache[id] = v;
                    }
                    catch (Exception ex) { Log.Warn($"Конкурс: матч {id} не загружен: {ex.Message}"); pending++; }
                }
                else pending++;
            }
            games.Add(new Dictionary<string, object?>
            {
                ["id"] = id, ["start"] = start, ["dur"] = dur, ["win"] = win,
                ["k"] = (int)Long("kills"), ["d"] = (int)Long("deaths"), ["a"] = (int)Long("assists"), ["lh"] = (int)Long("last_hits"),
                ["parsed"] = parsed, ["bkb"] = parsed ? bkb : null, ["rapier"] = rapier, ["d10"] = d10
            });
        }
        SaveCache(cache);
        Log.Info($"Конкурс: матчей за время конкурса {games.Count}, загружено полных {fetched}, отложено {pending}");
        return (games, pending);
    }

    /// <summary>Сколько раз игрок умер до 10:00 — по журналам убийств всех игроков разобранного матча. null — журнала нет.</summary>
    private static async Task<int?> DeathsBefore10Async(HttpClient http, string url, long account)
    {
        using var r = await http.GetAsync(url).ConfigureAwait(false);
        NetworkLog.Record("GET", url.Split('?')[0], ((int)r.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture) + " (конкурс)");
        r.EnsureSuccessStatusCode();
        await using var s = await r.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(s).ConfigureAwait(false);
        if (!doc.RootElement.TryGetProperty("players", out var players) || players.ValueKind != JsonValueKind.Array) return null;
        int hero = 0;
        foreach (var p in players.EnumerateArray())
            if (p.TryGetProperty("account_id", out var a) && a.ValueKind == JsonValueKind.Number && a.GetInt64() == account
                && p.TryGetProperty("hero_id", out var h) && h.ValueKind == JsonValueKind.Number) hero = h.GetInt32();
        if (App.Host.HeroNpcName(hero) is not string npc) return null;
        int deaths = 0;
        bool any = false;
        foreach (var p in players.EnumerateArray())
        {
            if (!p.TryGetProperty("kills_log", out var log) || log.ValueKind != JsonValueKind.Array) continue;
            any = true;
            foreach (var k in log.EnumerateArray())
                if (k.TryGetProperty("key", out var key) && key.GetString() == npc
                    && k.TryGetProperty("time", out var t) && t.ValueKind == JsonValueKind.Number && t.GetDouble() < 600) deaths++;
        }
        return any ? deaths : null;
    }

    private static Dictionary<long, int> LoadCache()
    {
        try
        {
            if (File.Exists(CacheFile))
                return JsonSerializer.Deserialize<Dictionary<long, int>>(File.ReadAllText(CacheFile)) ?? new();
        }
        catch (Exception ex) { Log.Warn("Конкурс: кэш не прочитан: " + ex.Message); }
        return new();
    }

    private static void SaveCache(Dictionary<long, int> cache)
    {
        try
        {
            Directory.CreateDirectory(AppPaths.Cache);
            File.WriteAllText(CacheFile, JsonSerializer.Serialize(cache));
        }
        catch (Exception ex) { Log.Warn("Конкурс: кэш не сохранён: " + ex.Message); }
    }

    /// <summary>(статус, null) или (null, текст ошибки от сервера / null — сеть).</summary>
    public static async Task<(ContestStatus? Status, string? Error, DateTime? StartsUtc)> CheckAsync(long account, string? contact, string version)
    {
        // 0.44.1: матчи скачиваем отсюда (с адреса игрока): OpenDota часто не пускает сервер на Cloudflare (429)
        List<Dictionary<string, object?>>? games = null;
        int pending = 0;
        if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() >= StartUnix)
        {
            try { (games, pending) = await CollectAsync(account).ConfigureAwait(false); }
            catch (Exception ex)
            {
                Log.Warn("Конкурс: матчи из OpenDota не загружены: " + ex.Message);
                return (null, Loc.T(HistoryFetch.MessageKey(HistoryFetch.Classify(ex))), null);
            }
        }
        try
        {
            var body = JsonSerializer.Serialize(new { account, contact = string.IsNullOrWhiteSpace(contact) ? null : contact.Trim(), v = version, games, pending });
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            var (res, url) = await Roshiq.Core.Net.ServerApi.SendAsync(http, u =>
            {
                var req = new HttpRequestMessage(HttpMethod.Post, u) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
                req.Headers.Add("X-Roshiq-Client", "desktop/" + version);
                return req;
            }, "/contest/check", acceptFallback: CheckFallbackAsync).ConfigureAwait(false);
            using var resGuard = res;
            var json = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
            NetworkLog.Record("POST", url, ((int)res.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture) + " (конкурс ачивок)");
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
