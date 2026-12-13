using System.Globalization;
using System.Text.Json;

namespace Roshiq.Data;

/// <summary>0.44: матч игрока для «Итогов года» — строка из OpenDota players/{id}/matches (только нужные поля).</summary>
/// <param name="MultiKills">Мульти-убийства (2 — дабл … 5 — рампага); есть только у матчей, запись которых OpenDota разобрала.</param>
public sealed record YearMatch(long MatchId, int HeroId, bool? Win, int Kills, int Deaths, int Assists, int DurationSec, long StartTime, int Gpm,
    IReadOnlyDictionary<int, int>? MultiKills = null)
{
    public DateTime StartUtc => DateTimeOffset.FromUnixTimeSeconds(StartTime).UtcDateTime;
}

/// <summary>Герой за год: игры и победы.</summary>
public sealed record HeroYear(int HeroId, int Games, int Wins)
{
    public double WinRate => Games > 0 ? Wins / (double)Games : 0;
}

/// <summary>Рекорд года: значение, герой и матч.</summary>
public sealed record YearRecord(int Value, int HeroId, long MatchId, DateTime StartUtc);

/// <summary>Итоги года одного игрока. <see cref="Title"/> — ключ «звания года» (yr_title_*).</summary>
public sealed record YearStats(
    int Year, int Matches, int Wins, double Hours, int HeroPool,
    HeroYear? TopHero, HeroYear? BestHero,
    YearRecord? MaxKills, YearRecord? MaxDeaths, YearRecord? LongestGame, YearRecord? BestGpm,
    int Deathless, int NightGames, int WinStreak, int LoseStreak,
    int Parsed, int Rampages, int UltraKills, YearRecord? FirstRampage,
    double AvgDeaths, double AvgGpm, double AvgMinutes, string Title)
{
    public double WinRate => Matches > 0 ? Wins / (double)Matches : 0;
}

/// <summary>
/// 0.44: «Итоги года» по матчам OpenDota — сколько сыграно, любимый герой, рекорды, серии, ночные игры, рампаги
/// (только в разобранных матчах) и «звание года». Чистый расчёт без сети, чтобы его можно было проверить тестами.
/// </summary>
public static class YearRecap
{
    /// <summary>Меньше матчей — итогов нет: рекорды и звание из пары игр ничего не говорят.</summary>
    public const int MinMatches = 5;
    /// <summary>Игра «без смертей» засчитывается, если длилась хотя бы столько: короткие ливы не в счёт.</summary>
    public const int DeathlessMinSec = 20 * 60;
    /// <summary>Ночная игра — начата с 2:00 до 6:00 по местному времени.</summary>
    public const int NightFrom = 2, NightTo = 6;

    /// <summary>Поля, которые просим у OpenDota сверх обычных (match_id, player_slot, radiant_win, duration приходят всегда).</summary>
    public static readonly IReadOnlyList<string> Fields = new[] { "hero_id", "start_time", "kills", "deaths", "assists", "gold_per_min", "multi_kills" };

    /// <summary>Разобрать ответ players/{id}/matches. Битые строки пропускаются.</summary>
    public static IReadOnlyList<YearMatch> Parse(JsonElement root)
    {
        var list = new List<YearMatch>();
        if (root.ValueKind != JsonValueKind.Array) return list;
        foreach (var e in root.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.Object) continue;
            long Long(string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out var x) ? x : 0;
            int Int(string n) => (int)Math.Clamp(Long(n), int.MinValue, int.MaxValue);
            long id = Long("match_id");
            int hero = Int("hero_id");
            if (id <= 0 || hero <= 0) continue;
            bool? win = null;
            if (e.TryGetProperty("radiant_win", out var rw) && rw.ValueKind is JsonValueKind.True or JsonValueKind.False)
                win = rw.GetBoolean() == (Int("player_slot") < 128);
            Dictionary<int, int>? mk = null;
            if (e.TryGetProperty("multi_kills", out var m) && m.ValueKind == JsonValueKind.Object)
            {
                mk = new Dictionary<int, int>();
                foreach (var p in m.EnumerateObject())
                    if (int.TryParse(p.Name, NumberStyles.None, CultureInfo.InvariantCulture, out var k) && p.Value.ValueKind == JsonValueKind.Number)
                        mk[k] = p.Value.GetInt32();
            }
            list.Add(new YearMatch(id, hero, win, Int("kills"), Int("deaths"), Int("assists"), Int("duration"), Long("start_time"), Int("gold_per_min"), mk));
        }
        return list;
    }

    /// <summary>Сколько дней назад от «сейчас» начинается год (параметр date у OpenDota), с запасом в сутки на часовые пояса.</summary>
    public static int DaysSinceYearStart(int year, DateTime utcNow) =>
        Math.Max(1, (int)Math.Ceiling((utcNow - new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalDays) + 1);

    /// <summary>Посчитать итоги. Матчи другого года (по местному времени) отбрасываются. null — матчей меньше <see cref="MinMatches"/>.</summary>
    public static YearStats? Compute(IEnumerable<YearMatch> all, int year, TimeZoneInfo zone)
    {
        DateTime Local(YearMatch m) => TimeZoneInfo.ConvertTimeFromUtc(m.StartUtc, zone);
        var games = all.Where(m => m.StartTime > 0 && Local(m).Year == year)
            .GroupBy(m => m.MatchId).Select(g => g.First())
            .OrderBy(m => m.StartTime).ToList();
        if (games.Count < MinMatches) return null;

        int wins = games.Count(m => m.Win == true);
        double hours = games.Sum(m => Math.Max(0, m.DurationSec)) / 3600.0;
        var heroes = games.GroupBy(m => m.HeroId).Select(g => new HeroYear(g.Key, g.Count(), g.Count(m => m.Win == true))).ToList();
        var top = heroes.OrderByDescending(h => h.Games).ThenByDescending(h => h.Wins).ThenBy(h => h.HeroId).FirstOrDefault();
        var best = heroes.Where(h => h.Games >= 10).OrderByDescending(h => h.WinRate).ThenByDescending(h => h.Games).ThenBy(h => h.HeroId).FirstOrDefault();

        YearRecord? Max(Func<YearMatch, int> f, Func<YearMatch, bool>? where = null)
        {
            var m = games.Where(where ?? (_ => true)).OrderByDescending(f).ThenBy(x => x.StartTime).FirstOrDefault();
            return m == null || f(m) <= 0 ? null : new YearRecord(f(m), m.HeroId, m.MatchId, m.StartUtc);
        }

        // серии подряд (матч без итога серию обрывает)
        int winStreak = 0, loseStreak = 0, w = 0, l = 0;
        foreach (var m in games)
        {
            if (m.Win == true) { w++; l = 0; }
            else if (m.Win == false) { l++; w = 0; }
            else { w = 0; l = 0; }
            winStreak = Math.Max(winStreak, w);
            loseStreak = Math.Max(loseStreak, l);
        }

        var parsed = games.Where(m => m.MultiKills != null).ToList();
        int K(YearMatch m, int n) => m.MultiKills != null && m.MultiKills.TryGetValue(n, out var c) ? c : 0;
        int rampages = parsed.Sum(m => K(m, 5));
        int ultras = parsed.Sum(m => K(m, 4));
        var firstRampage = parsed.FirstOrDefault(m => K(m, 5) > 0);

        int night = games.Count(m => Local(m).Hour is >= NightFrom and < NightTo);
        int deathless = games.Count(m => m.Deaths == 0 && m.DurationSec >= DeathlessMinSec);
        double avgDeaths = games.Average(m => m.Deaths);
        double avgGpm = games.Where(m => m.Gpm > 0).Select(m => (double)m.Gpm).DefaultIfEmpty(0).Average();
        double avgMin = games.Average(m => m.DurationSec) / 60.0;

        var stats = new YearStats(year, games.Count, wins, hours, heroes.Count, top, best,
            Max(m => m.Kills), Max(m => m.Deaths), Max(m => m.DurationSec), Max(m => m.Gpm),
            deathless, night, winStreak, loseStreak,
            parsed.Count, rampages, ultras,
            firstRampage == null ? null : new YearRecord(K(firstRampage, 5), firstRampage.HeroId, firstRampage.MatchId, firstRampage.StartUtc),
            avgDeaths, avgGpm, avgMin, "");
        return stats with { Title = TitleFor(stats) };
    }

    /// <summary>«Звание года» — первое подходящее по порядку: самые заметные привычки идут раньше.</summary>
    public static string TitleFor(YearStats s)
    {
        int n = s.Matches;
        if (s.Rampages >= 3) return "rampage";
        if (s.NightGames >= 10 && s.NightGames >= n * 0.25) return "owl";
        if (s.TopHero is { } t && n >= 30 && t.Games >= n * 0.3) return "loyal";
        if (n >= 20 && s.AvgDeaths >= 8.5) return "kamikaze";
        if (n >= 20 && s.AvgDeaths <= 4.5) return "immortal";
        if (n >= 20 && s.AvgGpm >= 550) return "farmer";
        if (n >= 20 && s.AvgMinutes >= 45) return "marathon";
        if (s.HeroPool >= 50) return "collector";
        if (n >= 700) return "grinder";
        if (s.LoseStreak >= 7) return "unbreakable";
        return "player";
    }
}
