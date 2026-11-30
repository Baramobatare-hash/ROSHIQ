using System.Text.Json;
using System.Text.Json.Serialization;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Models;
using Roshiq.Data;

namespace Roshiq.Recommendations;

/// <summary>Совет на линию против одного соперника: общие советы по его признакам + ваш личный опыт против него.</summary>
public sealed record LaneOpponentAdvice(Hero Hero, IReadOnlyList<LaneTip> Tips, int? GamesAgainst, double? WinRateAgainst,
    LaneMatchup? Lane = null)
{
    /// <summary>
    /// Статистика линии против этого героя (STRATZ): «линию выигрывают 46%, проигрывают 38%». Если его часто проигрывают
    /// всухую — отдельное предупреждение. Пусто, если данных мало.
    /// </summary>
    public string LaneLine(Language lang)
    {
        if (Lane is not { Matches: >= LaneAdvisor.MinLaneMatches } m) return "";
        int w = (int)Math.Round(m.WinRate * 100), l = (int)Math.Round(m.LossRate * 100);
        // соперник по линии угадан по его основной позиции, а статистика — пара «герой против героя»: оговариваем это в тексте
        var text = lang == Language.English
            ? $"Lane vs him (if he is in your lane): won {w}%, lost {l}% (STRATZ, {m.Matches:N0} games)."
            : $"Линию против него (если он на вашей линии) выигрывают {w}%, проигрывают {l}% (STRATZ, {m.Matches:N0} игр).";
        if (m.Edge <= -0.08)
            text += lang == Language.English ? " This lane is usually hard: stay near your tower, take only safe last hits and ask your support or mid for help early."
                : " Обычно эта линия тяжёлая: держитесь ближе к своей вышке, добивайте только безопасных крипов и заранее попросите помощи у саппорта или мидера.";
        else if (m.Edge >= 0.08)
            text += lang == Language.English ? " This lane usually favors you: hit him when he walks up to last-hit, but back off if their mid or support goes missing."
                : " Обычно эта линия в вашу пользу: бейте его, когда он подходит добивать, но отходите, если на мини-карте пропал вражеский мидер или саппорт.";
        if (m.StompLossRate >= 0.2)
            text += lang == Language.English ? $" Lost badly in {m.StompLossRate:P0} of games."
                : $" В {m.StompLossRate:P0} игр линию против него проигрывают всухую.";
        return text;
    }

    public string Personal(Language lang) => GamesAgainst is int g && WinRateAgainst is double wr
        ? lang == Language.English ? $"you win {wr:P0} of {g} games against him" : $"против него у вас {wr:P0} побед за {g} игр"
        : "";
}

/// <summary>Советы на линию: только общие правила игры по признакам героев и ваша собственная статистика.</summary>
public static class LaneAdvisor
{
    public const int TipsPerHero = 2;
    /// <summary>Меньше игр в паре — статистику линии не показываем: слишком шумно.</summary>
    public const int MinLaneMatches = 150;
    /// <summary>Перекос линии (Edge), с которого статистика говорит «линия в вашу пользу» / «тяжёлая линия».</summary>
    public const double EdgeThreshold = 0.08;

    /// <param name="lane">Итог линии вашего героя против соперника (STRATZ) или null, если герой ещё не выбран.</param>
    public static IReadOnlyList<LaneOpponentAdvice> Advise(IEnumerable<Hero> laneOpponents, IReadOnlyList<LaneTip> rules,
        IReadOnlyDictionary<int, (int Games, int Wins)>? against = null, int minGames = 5, Func<Hero, LaneMatchup?>? lane = null)
    {
        var result = new List<LaneOpponentAdvice>();
        foreach (var h in laneOpponents)
        {
            var stat = lane?.Invoke(h) is { Matches: >= MinLaneMatches } s ? s : null;
            // советы не должны спорить со статистикой линии: в выгодной линии не говорим «не ищите драки» и «не подходите»,
            // в тяжёлой — «давите его»
            var tips = rules.Where(r => h.Has(r.Trait))
                .Where(r => stat == null
                    || !(stat.Edge >= EdgeThreshold && r.Trait is "early_game" or "stun")
                    && !(stat.Edge <= -EdgeThreshold && r.Trait == "late_game"))
                .Take(TipsPerHero).ToList();
            int? games = null;
            double? wr = null;
            if (against != null && against.TryGetValue(h.Id, out var a) && a.Games >= minGames)
            {
                games = a.Games;
                wr = (double)a.Wins / a.Games;
            }
            if (tips.Count > 0 || games != null || stat != null) result.Add(new LaneOpponentAdvice(h, tips, games, wr, stat));
        }
        return result;
    }
}

public enum TeamPhase { Even, EarlyStronger, LateStronger }

/// <summary>Сравнение составов по фазам игры: у кого сила рано, у кого поздно.</summary>
public sealed record TeamTiming(TeamPhase Ours, IReadOnlyList<Hero> OurEarly, IReadOnlyList<Hero> OurLate,
    IReadOnlyList<Hero> TheirEarly, IReadOnlyList<Hero> TheirLate)
{
    /// <summary>
    /// Главный план на игру одной строкой. Это склонность состава по признакам героев, а не оценка текущей силы:
    /// реальный перевес зависит от фарма, предметов и карты, поэтому формулировки условные.
    /// </summary>
    public (string Ru, string En)? Plan => Ours switch
    {
        TeamPhase.EarlyStronger => ("По героям ваш состав скорее силён в начале игры — если линии прошли ровно, выгоднее давить вышки и Рошана до 25–30 минут.",
            "By hero traits your draft leans early — if the lanes went even, pressuring towers and Roshan before 25–30 minutes pays off."),
        TeamPhase.LateStronger => ("По героям ваш состав скорее силён позже — если враг давит, не отдавайте лишних смертей: фармите безопасные линии и защищайте вышки 2-го ряда вместе.",
            "By hero traits your draft leans late — if the enemy is pressing, avoid needless deaths: farm safe lanes and defend tier-2 towers together."),
        _ => null
    };
}

/// <summary>Пики силы: фазы составов и момент, когда у вас появился ключевой предмет.</summary>
public static class PowerSpikes
{
    /// <summary>Предметы, после которых у героя заметно меняется сила в драке (вне зависимости от цены).</summary>
    public static readonly IReadOnlySet<string> SpikeItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "item_black_king_bar", "item_blink", "item_bfury", "item_radiance", "item_desolator", "item_manta", "item_ultimate_scepter",
        "item_aghanims_shard", "item_echo_sabre", "item_maelstrom", "item_mjollnir", "item_skadi", "item_butterfly", "item_satanic",
        "item_hand_of_midas", "item_shadow_blade", "item_silver_edge", "item_sange_and_yasha", "item_kaya_and_sange", "item_yasha_and_kaya",
        "item_orchid", "item_bloodthorn", "item_force_staff", "item_glimmer_cape", "item_dagon",
        "item_assault", "item_heart", "item_abyssal_blade", "item_basher", "item_monkey_king_bar", "item_daedalus",
        "item_greater_crit", "item_nullifier", "item_refresher", "item_octarine_core", "item_pipe", "item_crimson_guard",
        "item_hurricane_pike", "item_harpoon", "item_disperser", "item_gleipnir", "item_overwhelming_blink",
        "item_swift_blink", "item_arcane_blink", "item_wind_waker", "item_witch_blade", "item_parasma", "item_khanda", "item_revenants_brooch"
    };

    /// <summary>Предметы на доход: о них сообщаем нейтрально, без призыва к драке.</summary>
    public static readonly IReadOnlySet<string> FarmItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "item_hand_of_midas", "item_bfury"
    };

    /// <summary>Командные и спасающие предметы: о них — «держитесь рядом с союзниками», а не «герой стал сильнее».</summary>
    public static readonly IReadOnlySet<string> TeamItems = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "item_force_staff", "item_glimmer_cape", "item_pipe", "item_crimson_guard", "item_solar_crest", "item_lotus_orb"
    };

    /// <summary>Ключ текста уведомления о готовом предмете: доходный — «фарм быстрее», командный — «держитесь с союзниками»,
    /// остальные — без приказа драться.</summary>
    public static string ItemMessageKey(string itemKey) =>
        FarmItems.Contains(itemKey) ? "spike_item_farm" : TeamItems.Contains(itemKey) ? "spike_item_team" : "spike_item";

    public static TeamTiming Compare(IReadOnlyList<Hero> allies, IReadOnlyList<Hero> enemies)
    {
        var oe = allies.Where(h => h.Has("early_game")).ToList();
        var ol = allies.Where(h => h.Has("late_game")).ToList();
        var te = enemies.Where(h => h.Has("early_game")).ToList();
        var tl = enemies.Where(h => h.Has("late_game")).ToList();
        int early = oe.Count - te.Count, late = ol.Count - tl.Count;
        var phase = TeamPhase.Even;
        if (allies.Count >= 3 && enemies.Count >= 3)
        {
            // перевес считаем, только если он заметный и не противоречит сам себе
            if (early - late >= 2) phase = TeamPhase.EarlyStronger;
            else if (late - early >= 2) phase = TeamPhase.LateStronger;
        }
        return new TeamTiming(phase, oe, ol, te, tl);
    }

    /// <summary>Сколько секунд после окна подсказка по времени ещё уместна (дольше — снимается без показа).</summary>
    public const int ReminderGraceSec = 60;

    /// <summary>
    /// Подсказка по времени игры (один раз за матч на каждую). По таймеру известна только склонность состава
    /// по признакам героев, а не кто сильнее сейчас, — поэтому текст условный. Until — до какой секунды игры она уместна.
    /// </summary>
    public static (string Key, string Ru, string En, int Until)? ClockReminder(TeamTiming t, int clock)
    {
        if (t.Ours == TeamPhase.EarlyStronger && clock is >= 720 and < 780)
            return ("spike_push", "По составу это окно для давления: если по фарму вы не отстаёте, вместе выгоднее брать вышки и Рошана сейчас, чем позже.",
                "By draft this is a window to press: if you are not behind in farm, towers and Roshan together pay off more now than later.", 780 + ReminderGraceSec);
        if (t.Ours == TeamPhase.EarlyStronger && clock is >= 1680 and < 1740)
            return ("spike_closing", "Ранняя склонность вашего состава со временем слабеет — если есть преимущество, не затягивайте игру.",
                "Your draft's early lean fades with time — if you have the advantage, don't drag the game out.", 1740 + ReminderGraceSec);
        if (t.Ours == TeamPhase.LateStronger && clock is >= 600 and < 660)
            return ("spike_survive", "По героям у врагов сейчас более сильное время — не начинайте драки без явного перевеса. Если на вышку 1-го ряда пришли все враги, лучше отдать её, чем 2–3 героев; вышки 2-го ряда защищайте вместе.",
                "By hero traits the enemy is stronger right now — don't start fights without a clear edge. If all five come to a tier-1 tower, give it up rather than 2–3 heroes; defend tier-2 towers together.", 660 + ReminderGraceSec);
        if (t.Ours == TeamPhase.LateStronger && clock is >= 2100 and < 2160)
            return ("spike_now", "По героям ваш состав скорее выигрывает от долгой игры — если по фарму и предметам не отстаёте, драки становятся выгоднее.",
                "By hero traits your draft likely gains from a long game — if you are not behind in farm and items, fights get more favourable.", 2160 + ReminderGraceSec);
        return null;
    }

    /// <summary>Новый ключевой предмет в инвентаре (первый раз за матч) — пик силы героя.</summary>
    public static IReadOnlyList<string> NewSpikes(IEnumerable<string> ownedNow, ISet<string> alreadyAnnounced, Func<string, int?> cost, IEnumerable<string> buildCore)
    {
        var core = new HashSet<string>(buildCore, StringComparer.OrdinalIgnoreCase);
        var list = new List<string>();
        foreach (var key in ownedNow.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            bool spike = SpikeItems.Contains(key) || (core.Contains(key) && cost(key) is >= 2500);
            if (spike && alreadyAnnounced.Add(key)) list.Add(key);
        }
        return list;
    }
}

/// <summary>Мета-сборка героя по популярности предметов OpenDota (что сейчас реально собирают).</summary>
public sealed record MetaItem(string ItemKey, int Count, double Share);

public sealed class MetaBuild
{
    public int HeroId { get; init; }
    public DateTime FetchedUtc { get; init; }
    public Dictionary<BuildPhase, List<MetaItem>> Phases { get; init; } = new();
    public int TotalItems => Phases.Values.Sum(p => p.Count);
}

public static class MetaBuildBuilder
{
    /// <summary>Расходники и мелочь, которые не показываем в средних и поздних фазах.</summary>
    private static readonly HashSet<string> Consumables = new(StringComparer.OrdinalIgnoreCase)
    {
        "item_tango", "item_flask", "item_clarity", "item_faerie_fire", "item_enchanted_mango", "item_ward_observer", "item_ward_sentry",
        "item_ward_dispenser", "item_tpscroll", "item_smoke_of_deceit", "item_dust", "item_blood_grenade", "item_tome_of_knowledge",
        "item_cheese", "item_aegis", "item_refresher_shard", "item_famango", "item_great_famango", "item_greater_famango"
    };

    /// <summary>
    /// Собрать мету из ответа itemPopularity: фаза → (id предмета → сколько раз купили).
    /// idToKey — соответствие числового id предмета ключу item_xxx; known — предмет есть в базе ROSHIQ.
    /// </summary>
    public static MetaBuild Build(int heroId, IReadOnlyDictionary<BuildPhase, IReadOnlyDictionary<int, int>> raw,
        IReadOnlyDictionary<int, string> idToKey, Func<string, bool> known, int perPhase = 6)
    {
        var phases = new Dictionary<BuildPhase, List<MetaItem>>();
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var phase in new[] { BuildPhase.Start, BuildPhase.Early, BuildPhase.Mid, BuildPhase.Late })
        {
            if (!raw.TryGetValue(phase, out var counts) || counts.Count == 0) continue;
            var candidates = counts
                .Where(kv => idToKey.TryGetValue(kv.Key, out var k) && known(k))
                .Select(kv => (Key: idToKey[kv.Key], Count: kv.Value))
                .Where(x => phase == BuildPhase.Start || !Consumables.Contains(x.Key))
                .ToList();
            int max = candidates.Count == 0 ? 0 : candidates.Max(x => x.Count);
            var items = candidates
                .Where(x => phase == BuildPhase.Start || !used.Contains(x.Key))   // предмет — в первой фазе, где его покупают
                .OrderByDescending(x => x.Count)
                .Take(perPhase)
                .Select(x => new MetaItem(x.Key, x.Count, max == 0 ? 0 : (double)x.Count / max))
                .ToList();
            foreach (var i in items) used.Add(i.ItemKey);
            if (items.Count > 0) phases[phase] = items;
        }
        return new MetaBuild { HeroId = heroId, FetchedUtc = DateTime.UtcNow, Phases = phases };
    }
}

/// <summary>Кэш мета-сборок (cache\\meta_builds.json), обновляется не чаще раза в 3 дня на героя.</summary>
public sealed class MetaBuildCache
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly string _path;
    private readonly object _sync = new();
    private Dictionary<int, MetaBuild> _builds = new();

    public MetaBuildCache(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path)) _builds = JsonSerializer.Deserialize<Dictionary<int, MetaBuild>>(File.ReadAllText(path), Json) ?? new();
        }
        catch (Exception ex) { Log.Warn("Кэш мета-сборок повреждён: " + ex.Message); }
    }

    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(3);

    public MetaBuild? Get(int heroId) { lock (_sync) return _builds.TryGetValue(heroId, out var b) ? b : null; }

    public bool IsStale(int heroId) => Get(heroId) is not { } b || DateTime.UtcNow - b.FetchedUtc > MaxAge;

    public void Set(MetaBuild build)
    {
        lock (_sync)
        {
            _builds[build.HeroId] = build;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(_path, JsonSerializer.Serialize(_builds, Json));
            }
            catch (Exception ex) { Log.Warn("Не удалось сохранить мета-сборки: " + ex.Message); }
        }
    }

    /// <summary>Фаза OpenDota (start_game_items…) → фаза сборки ROSHIQ.</summary>
    public static BuildPhase? PhaseOf(string openDotaKey) => openDotaKey switch
    {
        "start_game_items" => BuildPhase.Start,
        "early_game_items" => BuildPhase.Early,
        "mid_game_items" => BuildPhase.Mid,
        "late_game_items" => BuildPhase.Late,
        _ => null
    };
}
