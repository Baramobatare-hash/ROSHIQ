using System.Text.Json;
using System.Text.Json.Serialization;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Models;
using Roshiq.Data;

namespace Roshiq.Recommendations;

// =====================================================================================
// Личный темп: сравнение текущего матча с вашими же прошлыми матчами
// =====================================================================================

/// <summary>Сравнение на контрольной точке: сейчас против вашего обычного значения.</summary>
public sealed record PaceCheck(int Clock, int Current, int Usual, int Matches, bool SameHero)
{
    public int Delta => Current - Usual;
}

/// <summary>Предмет куплен раньше или позже вашего среднего.</summary>
public sealed record ItemPace(string ItemKey, int At, ItemBenchmark Bench)
{
    public int Delta => At - Bench.AvgSec;
}

/// <summary>
/// Ваш обычный темп по истории: добивания к 10/15/20 минуте и тайминги предметов. Сначала — матчи на этом герое,
/// если их меньше трёх — на этой роли. Ничего не выдумывает: нет истории — нет сравнения.
/// </summary>
public sealed class PaceAdvisor
{
    public const int MinMatches = 3;
    public static readonly int[] Checkpoints = { 600, 900, 1200 };

    private readonly List<MatchRecord> _hero;
    private readonly List<MatchRecord> _role;
    private readonly List<MatchRecord> _all;
    private readonly HashSet<int> _announced = new();
    private readonly HashSet<string> _itemsAnnounced = new(StringComparer.OrdinalIgnoreCase);

    public PaceAdvisor(IEnumerable<MatchRecord> history, int heroId, Position position, string? excludeId = null)
    {
        _all = history.Where(m => m.Id != excludeId).ToList();
        var gsi = _all.Where(m => m.FromGsi && m.Samples.Count > 0).ToList();
        _hero = gsi.Where(m => m.HeroId == heroId && m.Position == position).ToList();   // тот же герой в той же роли
        _role = gsi.Where(m => m.Position == position).ToList();
        HeroId = heroId;
        Position = position;
    }

    public int HeroId { get; }
    public Position Position { get; }

    /// <summary>
    /// Роль матча уточнилась (автоопределение после старта): тот же советник для новой роли.
    /// Уже объявленные точки и предметы не повторяются; история заново не читается.
    /// </summary>
    public PaceAdvisor ForPosition(Position position)
    {
        var next = new PaceAdvisor(_all, HeroId, position);
        next._announced.UnionWith(_announced);
        next._itemsAnnounced.UnionWith(_itemsAnnounced);
        return next;
    }

    public (int Avg, int Matches, bool SameHero)? UsualLastHits(int clock)
    {
        static List<int> Values(IEnumerable<MatchRecord> src, int c) =>
            src.Select(m => m.LastHitsAt(c)).Where(v => v != null).Select(v => v!.Value).ToList();
        // медиана и проверка разброса: при шумной выборке на герое берём роль, при шумной роли — молчим
        var h = Values(_hero, clock);
        if (h.Count >= MinMatches && !MatchStats.IsNoisy(h)) return ((int)Math.Round(MatchStats.Median(h)), h.Count, true);
        var r = Values(_role, clock);
        if (r.Count >= MinMatches && !MatchStats.IsNoisy(r)) return ((int)Math.Round(MatchStats.Median(r)), r.Count, false);
        return null;
    }

    /// <summary>Контрольная точка (10:00, 15:00, 20:00), о которой пора сообщить; каждая — один раз.</summary>
    public PaceCheck? CheckpointDue(int clock, int? lastHits)
    {
        if (lastHits is not int lh) return null;
        foreach (var cp in Checkpoints)
        {
            if (clock < cp || clock >= cp + 20 || !_announced.Add(cp)) continue;
            var usual = UsualLastHits(cp);
            return usual == null ? null : new PaceCheck(cp, lh, usual.Value.Avg, usual.Value.Matches, usual.Value.SameHero);
        }
        return null;
    }

    /// <summary>Сравнить время покупки предмета с медианой (нужно минимум 3 прошлых матча). Каждый предмет — один раз.</summary>
    public ItemPace? ItemDue(MatchRecord current, string itemKey, int at)
    {
        if (current.IsApproxTiming(itemKey) || !_itemsAnnounced.Add(itemKey)) return null;
        var bench = MatchStats.Benchmark(_all, current, itemKey);
        if (bench == null || bench.Matches < MinMatches) return null;
        return new ItemPace(itemKey, at, bench);
    }
}

// =====================================================================================
// Разбор смертей
// =====================================================================================

public sealed record DeathSummary(
    int Total,
    int Early,
    int Mid,
    int Late,
    int WithLotsOfGold,
    int WithoutTeleport,
    int AvgGoldAtRisk,
    int MaxGoldAtRisk,
    int LateWithoutBuyback);

public static class DeathAnalysis
{
    public const int EarlyEnd = GamePhases.LaneEnd;
    public const int MidEnd = GamePhases.MidEnd;
    public const int LotsOfGold = CoachThresholds.GoldAtRiskWarn;

    /// <summary>Сводка по смертям матча (только для матчей, записанных по GSI).</summary>
    public static DeathSummary? Analyze(MatchRecord m)
    {
        if (!m.FromGsi) return null;
        var d = m.DeathEvents;
        if (d.Count == 0) return new DeathSummary(0, 0, 0, 0, 0, 0, 0, 0, 0);
        return new DeathSummary(
            d.Count,
            d.Count(x => x.Clock < EarlyEnd),
            d.Count(x => x.Clock >= EarlyEnd && x.Clock < MidEnd),
            d.Count(x => x.Clock >= MidEnd),
            d.Count(x => x.GoldAtRisk >= LotsOfGold),
            d.Count(x => !x.HadTeleport && x.Clock >= CoachThresholds.NoTpAfterSeconds),
            (int)Math.Round(d.Average(x => x.GoldAtRisk)),
            d.Max(x => x.GoldAtRisk),
            d.Count(x => x.Clock >= CoachThresholds.BuybackFromSeconds && x.BuybackReady == false));
    }
}

// =====================================================================================
// Цель на следующую игру
// =====================================================================================

public enum GoalKind { GoldOnDeath, FewerDeaths, LastHits10, CarryTeleport, CourierStash, ItemTiming }

public sealed class GoalResult
{
    public string MatchId { get; set; } = "";
    public bool Achieved { get; set; }
    public int Value { get; set; }
    public DateTime Utc { get; set; }
}

/// <summary>Одна конкретная цель, выбранная по самой заметной ошибке прошлого матча.</summary>
public sealed class CoachGoal
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public GoalKind Kind { get; set; }
    /// <summary>Порог цели: золото, число смертей, добивания, секунды тайминга.</summary>
    public int Target { get; set; }
    public string? ItemKey { get; set; }
    public string FromMatchId { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public List<GoalResult> Results { get; set; } = new();
    public bool Closed { get; set; }

    [JsonIgnore] public int Achieved => Results.Count(r => r.Achieved);
}

public static class GoalEngine
{
    /// <summary>Сколько раз цель нужно выполнить, чтобы считать её освоенной.</summary>
    public const int AchieveToClose = 2;
    /// <summary>После стольких попыток цель всё равно сменяется, чтобы не застревать.</summary>
    public const int MaxAttempts = 5;
    /// <summary>Столько провалов подряд — цель слишком трудная сейчас: сменить, а не мучить.</summary>
    public const int MaxFailsInRow = 3;

    /// <summary>Смерти без телепорта после 5:00 (напоминания «нет ТП» не считаются — они бывают и без последствий).</summary>
    public static int DeathsWithoutTeleport(MatchRecord m) => m.DeathEvents.Count(d => !d.HadTeleport && d.Clock >= CoachThresholds.NoTpAfterSeconds);

    private static int AlertCount(MatchRecord m, params string[] keys) =>
        keys.Sum(k => m.Alerts.TryGetValue(k, out var c) ? c : 0);

    /// <summary>
    /// Проверить цель на матче. null — по этому матчу цель не измерить (нет данных или другая роль).
    /// Цели «чего-то не было» на неполной записи засчитать нельзя: отсутствие события в пропуске — не доказательство;
    /// замеченное нарушение при этом остаётся настоящим провалом.
    /// </summary>
    public static (bool Achieved, int Value)? Evaluate(CoachGoal goal, MatchRecord m)
    {
        if (!m.FromGsi) return null;
        (bool, int)? Absence(int v) => v == 0 && m.Partial ? null : (v == 0, v);
        switch (goal.Kind)
        {
            case GoalKind.GoldOnDeath:
                return Absence(m.DeathEvents.Count(d => d.GoldAtRisk >= goal.Target));
            case GoalKind.FewerDeaths:
                // не видели конец матча — смерти посчитаны только до обрыва
                if (m.Deaths <= goal.Target && m.Ended == false) return null;
                return (m.Deaths <= goal.Target, m.Deaths);
            case GoalKind.LastHits10:
            {
                if (m.Position is not (Position.Carry or Position.Mid or Position.Offlane)) return null;
                if (m.LastHitsAt(600) is not int lh) return null;
                return (lh >= goal.Target, lh);
            }
            case GoalKind.CarryTeleport:
            {
                // цель — меньше смертей без ТП, чем в матче, откуда она взята (Target — допустимое число)
                int v = DeathsWithoutTeleport(m);
                if (v <= goal.Target && m.Partial) return null;
                return (v <= goal.Target, v);
            }
            case GoalKind.CourierStash:
                return Absence(AlertCount(m, MatchAlerts.ItemsInStash, MatchAlerts.WardsInStash));
            case GoalKind.ItemTiming:
            {
                // тайминг, увиденный после пропуска данных, — не точный: исход цели неизвестен
                if (goal.ItemKey == null || !m.ItemTimings.TryGetValue(goal.ItemKey, out var at) || m.IsApproxTiming(goal.ItemKey)) return null;
                return (at <= goal.Target + 60, at);
            }
            default:
                return null;
        }
    }

    /// <summary>
    /// Выбрать одну самую заметную проблему матча и превратить её в цель. null — явных проблем нет.
    /// <paramref name="avoid"/> — виды целей, которые сейчас не предлагать (только что не получились все попытки подряд).
    /// </summary>
    public static CoachGoal? Suggest(MatchRecord m, IReadOnlyList<MatchRecord> history, IReadOnlyCollection<GoalKind>? avoid = null)
    {
        if (!m.FromGsi) return null;
        var others = history.Where(x => x.Id != m.Id).ToList();
        var candidates = new List<(double Severity, CoachGoal Goal)>();
        CoachGoal G(GoalKind kind, int target, string? item = null) =>
            new() { Kind = kind, Target = target, ItemKey = item, FromMatchId = m.MatchId ?? m.Id };

        int richDeaths = m.DeathEvents.Count(d => d.GoldAtRisk >= CoachThresholds.GoldAtRiskWarn);
        if (richDeaths >= 2) candidates.Add((richDeaths * 2.0, G(GoalKind.GoldOnDeath, CoachThresholds.GoldAtRiskWarn)));

        // выполнимая планка: вдвое меньше смертей без ТП, чем в этом матче
        int noTp = DeathsWithoutTeleport(m);
        if (noTp >= 2) candidates.Add((noTp * 1.5, G(GoalKind.CarryTeleport, noTp / 2)));

        var deathHistory = others.Where(x => x.Position == m.Position).Select(x => x.Deaths).ToList();
        if (deathHistory.Count >= 3)
        {
            double avg = deathHistory.Average();
            if (m.Deaths >= 7 && m.Deaths >= avg + 3)
                candidates.Add((m.Deaths - avg, G(GoalKind.FewerDeaths, Math.Max(1, (int)Math.Round(avg)))));
        }

        if (m.Position is Position.Carry or Position.Mid or Position.Offlane && m.LastHitsAt(600) is int lh10)
        {
            var usual = new PaceAdvisor(others, m.HeroId, m.Position.Value).UsualLastHits(600);
            if (usual != null && lh10 < usual.Value.Avg * 0.85)
                candidates.Add(((usual.Value.Avg - lh10) / 5.0, G(GoalKind.LastHits10, usual.Value.Avg)));
        }

        int stash = AlertCount(m, MatchAlerts.ItemsInStash, MatchAlerts.WardsInStash);
        if (stash >= 3) candidates.Add((stash, G(GoalKind.CourierStash, 0)));

        foreach (var (item, at) in m.ExactItemTimings)
        {
            var bench = MatchStats.Benchmark(others, m, item);
            if (bench == null || bench.Matches < 2 || at - bench.AvgSec < 180) continue;
            candidates.Add(((at - bench.AvgSec) / 60.0, G(GoalKind.ItemTiming, bench.AvgSec, item)));
        }

        if (avoid != null) candidates.RemoveAll(c => avoid.Contains(c.Goal.Kind));
        return candidates.Count == 0 ? null : candidates.OrderByDescending(c => c.Severity).First().Goal;
    }
}

/// <summary>Цели и их результаты: %AppData%\Roshiq\goals.json.</summary>
public sealed class GoalStore
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly string _path;
    private readonly object _sync = new();

    public GoalStore(string path)
    {
        _path = path;
        try
        {
            if (File.Exists(path)) Goals = JsonSerializer.Deserialize<List<CoachGoal>>(File.ReadAllText(path), Json) ?? new();
        }
        catch (Exception ex) { Log.Warn("Цели повреждены и будут сброшены: " + ex.Message); }
    }

    public List<CoachGoal> Goals { get; } = new();
    public event EventHandler? Changed;

    public CoachGoal? Active { get { lock (_sync) return Goals.LastOrDefault(g => !g.Closed); } }

    /// <summary>Последние результаты всех целей (новые — первыми).</summary>
    public IReadOnlyList<(CoachGoal Goal, GoalResult Result)> RecentResults(int max = 10)
    {
        lock (_sync)
            return Goals.SelectMany(g => g.Results.Select(r => (g, r))).OrderByDescending(x => x.r.Utc).Take(max).ToList();
    }

    /// <summary>
    /// После сохранения матча: проверить активную цель и, если целей нет, выбрать новую по этому матчу.
    /// Возвращает результат проверки (для уведомления), если он есть.
    /// </summary>
    public (CoachGoal Goal, GoalResult Result)? OnMatchSaved(MatchRecord m, IReadOnlyList<MatchRecord> history)
    {
        if (!m.FromGsi || m.MatchId == null) return null;
        (CoachGoal, GoalResult)? outcome = null;
        lock (_sync)
        {
            var active = Goals.LastOrDefault(g => !g.Closed);
            if (active != null && active.FromMatchId != m.MatchId && active.Results.All(r => r.MatchId != m.MatchId))
            {
                var ev = GoalEngine.Evaluate(active, m);
                if (ev != null)
                {
                    var result = new GoalResult { MatchId = m.MatchId, Achieved = ev.Value.Achieved, Value = ev.Value.Value, Utc = DateTime.UtcNow };
                    active.Results.Add(result);
                    outcome = (active, result);
                    bool stuck = active.Results.Count >= GoalEngine.MaxFailsInRow
                                 && active.Results.TakeLast(GoalEngine.MaxFailsInRow).All(r => !r.Achieved);
                    if (active.Achieved >= GoalEngine.AchieveToClose || active.Results.Count >= GoalEngine.MaxAttempts || stuck) active.Closed = true;
                }
            }
            if (!Goals.Any(g => !g.Closed))
            {
                // две последние цели сразу не повторяем — ни освоенные, ни проваленные: берём другую проблему матча
                // или даём передышку. Одна и та же цель игра за игрой перестаёт работать.
                var avoid = Goals.Where(g => g.Closed).TakeLast(2).Select(g => g.Kind).ToHashSet();
                var next = GoalEngine.Suggest(m, history, avoid);
                if (next != null) Goals.Add(next);
            }
            if (Goals.Count > 60) Goals.RemoveRange(0, Goals.Count - 60);
            Save();
        }
        Changed?.Invoke(this, EventArgs.Empty);
        return outcome;
    }

    public void Skip()
    {
        lock (_sync)
        {
            var active = Goals.LastOrDefault(g => !g.Closed);
            if (active == null) return;
            active.Closed = true;
            Save();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(Goals, Json));
        }
        catch (Exception ex) { Log.Warn("Не удалось сохранить цели: " + ex.Message); }
    }
}

// =====================================================================================
// Тренды
// =====================================================================================

public sealed record TrendSeries(string Key, IReadOnlyList<(DateTime Utc, double Value)> Points, double? Before, double? After)
{
    public double? Change => Before is double b && After is double a && Math.Abs(b) > 0.001 ? (a - b) / b : null;
}

public static class Trends
{
    /// <summary>Последние last матчей по метрике в хронологическом порядке и сравнение старой и новой половины (от 6 точек).</summary>
    public static TrendSeries Build(string key, IEnumerable<MatchRecord> records, Func<MatchRecord, double?> metric, int last = 30)
    {
        var points = records.OrderByDescending(m => m.StartedUtc)
            .Select(m => (m.StartedUtc, Value: metric(m)))
            .Where(x => x.Value != null)
            .Take(last)
            .Select(x => (x.StartedUtc, x.Value!.Value))
            .Reverse()
            .ToList();
        double? before = null, after = null;
        if (points.Count >= 6)
        {
            int half = points.Count / 2;
            before = points.Take(half).Average(p => p.Item2);
            after = points.Skip(points.Count - half).Average(p => p.Item2);
        }
        return new TrendSeries(key, points, before, after);
    }

    /// <summary>Доля побед: последние n матчей с известным итогом против n перед ними.</summary>
    public static (double? Recent, double? Previous) WinRate(IEnumerable<MatchRecord> records, int n = 10)
    {
        var known = records.Where(m => m.Result != MatchResult.Unknown).OrderByDescending(m => m.StartedUtc).ToList();
        double? Rate(IEnumerable<MatchRecord> g)
        {
            var list = g.ToList();
            return list.Count < 3 ? null : (double)list.Count(m => m.Result == MatchResult.Win) / list.Count;
        }
        return (Rate(known.Take(n)), Rate(known.Skip(n).Take(n)));
    }
}

// =====================================================================================
// Сводка после драфта
// =====================================================================================

public sealed record BriefLine(string Ru, string En, IReadOnlyList<Hero> Heroes);

public sealed record Briefing(IReadOnlyList<Hero> LaneOpponents, IReadOnlyList<BriefLine> Lines);

/// <summary>
/// Короткая сводка по видимому драфту противника: вероятные соперники по линии, главные угрозы по признакам героев
/// и у кого сила в начале или в конце игры. Только общедоступные свойства героев.
/// Строки адресованы роли игрока (кор / саппорт); если роль неизвестна — общий текст.
/// Конкретные предметы против состава врага — только в режиме «Тренировка» (как BriefingItem и lane_tips.txt):
/// в основном режиме вместо них — совет о поведении или ничего.
/// </summary>
public static class BriefingBuilder
{
    private static readonly Position[] Cores = { Position.Carry, Position.Mid, Position.Offlane };
    private static readonly Position[] Supports = { Position.SoftSupport, Position.HardSupport };
    private static readonly Position[] AttackCores = { Position.Carry, Position.Mid };
    private static readonly Position[] NonAttack = { Position.Offlane, Position.SoftSupport, Position.HardSupport };

    /// <summary>
    /// Текст строки для набора позиций. Ru/En — о поведении, без предметов (null — в основном режиме строки нет);
    /// ItemRu/ItemEn — с конкретными предметами, только для тренировки (null — и там текст о поведении).
    /// </summary>
    private sealed record RoleText(Position[]? For, string? Ru, string? En, string? ItemRu = null, string? ItemEn = null);

    /// <summary>Правило: признак, сколько героев с ним нужно, общий текст и тексты по ролям.</summary>
    private sealed class Rule
    {
        public Rule(string trait, int minHeroes, RoleText general, params RoleText[] byRole)
        {
            Trait = trait; MinHeroes = minHeroes; General = general; ByRole = byRole;
        }
        public string Trait { get; }
        public int MinHeroes { get; }
        public RoleText General { get; }
        public RoleText[] ByRole { get; }
    }

    private static readonly Rule[] Rules =
    {
        new Rule("invisibility", 1,
            new RoleText(null, "Невидимые герои — держитесь ближе к команде и следите за мини-картой.", "Invisible heroes — stay close to your team and watch the minimap.",
                "Невидимые герои — саппортам держать пыль и сентри, позже кому-то в команде взять гем.", "Invisible heroes — supports carry dust and sentries, later someone gets a gem."),
            new RoleText(Supports, "Невидимые герои — обнаружение на саппортах: заранее подумайте, где они будут нападать, и держитесь рядом с корами.",
                "Invisible heroes — detection is the supports' job: think ahead about where they'll strike and stay near your cores.",
                "Невидимые герои — держите пыль и сентри: обнаружение на саппортах.", "Invisible heroes — carry dust and sentries: detection is the supports' job."),
            new RoleText(Cores, "Невидимые герои — не фармите в одиночку далеко от своих вышек; обнаружение берут саппорты.",
                "Invisible heroes — don't farm alone far from your towers; supports handle detection.",
                "Невидимые герои — пока обнаружение на саппортах, позже кто-то в команде возьмёт гем.", "Invisible heroes — supports handle detection early; later someone on the team gets a gem.")),
        new Rule("illusions", 1,
            new RoleText(null, "Иллюзии — бейте настоящего героя, а не копии; хорошо работает урон по площади.", "Illusions — hit the real hero, not the copies; area damage works well.",
                "Иллюзии — пригодится урон по площади (Maelstrom, Battle Fury, Crimson Guard); бейте настоящего героя.", "Illusions — area damage pays off (Maelstrom, Battle Fury, Crimson Guard); hit the real hero.")),
        new Rule("summons", 1,
            new RoleText(null, "Призванные существа — урон по площади и сплэш (урон по соседним целям).", "Summons — area damage and cleave.")),
        new Rule("evasion", 1,
            new RoleText(null, "Уклонение — заклинания по нему не промахиваются, а атаки часто проходят мимо.", "Evasion — spells never miss him, attacks often do.",
                "Уклонение — корам с атаками пригодится MKB или Bloodthorn; заклинания по нему не промахиваются.", "Evasion — attack cores want MKB or Bloodthorn; spells never miss him."),
            new RoleText(AttackCores, "Уклонение — часть ваших ударов пройдёт мимо: начинайте драку с заклинаний и контроля союзников.",
                "Evasion — some of your hits will miss: open fights with spells and your allies' disables.",
                "Уклонение — корам с атаками пригодится MKB или Bloodthorn; заклинания по нему не промахиваются.", "Evasion — attack cores want MKB or Bloodthorn; spells never miss him."),
            new RoleText(NonAttack, "Уклонение — заклинания по нему не промахиваются: тратьте на него контроль и урон заклинаниями.",
                "Evasion — spells never miss him: use your disables and spell damage on him.")),
        new Rule("heal", 2,
            new RoleText(null, "Много лечения — убивайте цель быстро, одним заходом, и сначала бейте лекаря.", "Lots of healing — kill targets fast in one go and hit the healer first.",
                "Много лечения — снижайте его (Spirit Vessel, Shiva's).", "Lots of healing — reduce it (Spirit Vessel, Shiva's)."),
            new RoleText(Supports, "Много лечения — убивайте цель быстро, одним заходом, и сначала бейте лекаря.", "Lots of healing — kill targets fast in one go and hit the healer first.",
                "Много лечения — снижайте его: саппорту подойдёт Spirit Vessel.", "Lots of healing — cut it: Spirit Vessel suits a support."),
            new RoleText(Cores, "Много лечения — убивайте цель быстро, одним заходом, и сначала бейте лекаря.", "Lots of healing — kill targets fast in one go and hit the healer first.",
                "Много лечения — снижайте его (Shiva's Guard); сначала бейте лекаря.", "Lots of healing — reduce it (Shiva's Guard); hit the healer first.")),
        new Rule("lifesteal", 1,
            new RoleText(null, "Вампиризм — снижение лечения и контроль.", "Lifesteal — heal reduction and control.")),
        new Rule("magic_burst", 2,
            new RoleText(null, "Сильный магический прокаст — держите дистанцию и не стойте кучей.", "Heavy magic burst — keep distance and don't bunch up.",
                "Сильный магический прокаст — держите дистанцию, BKB / Pipe / Glimmer.", "Heavy magic burst — keep distance, BKB / Pipe / Glimmer."),
            new RoleText(Cores, "Сильный магический прокаст — держите дистанцию и не стойте кучей.", "Heavy magic burst — keep distance and don't bunch up.",
                "Сильный магический прокаст — держите дистанцию; корам пригодится BKB, а Pipe защитит всю команду.", "Heavy magic burst — keep distance; cores want BKB, and Pipe protects the whole team."),
            new RoleText(Supports, "Сильный магический прокаст — держитесь позади и не стойте рядом с союзниками.", "Heavy magic burst — stay behind and don't stand next to allies.",
                "Сильный магический прокаст — держитесь позади; саппортам пригодится Glimmer Cape.", "Heavy magic burst — stay behind; supports want Glimmer Cape.")),
        new Rule("physical_burst", 2,
            new RoleText(null, "Сильный физический урон — не заходите к ним первым без контроля союзников.", "Heavy physical damage — don't walk in first without your allies' disables.",
                "Сильный физический урон — броня, Ghost Scepter, Blade Mail.", "Heavy physical damage — armor, Ghost Scepter, Blade Mail."),
            new RoleText(Cores, "Сильный физический урон — не заходите к ним первым без контроля союзников.", "Heavy physical damage — don't walk in first without your allies' disables.",
                "Сильный физический урон — корам пригодятся броня и Blade Mail.", "Heavy physical damage — cores want armor and Blade Mail."),
            new RoleText(Supports, "Сильный физический урон — держитесь позади: саппорта ловят и убивают первым.", "Heavy physical damage — stay behind: supports get caught and killed first.",
                "Сильный физический урон — держитесь позади; саппортам пригодится Ghost Scepter.", "Heavy physical damage — stay behind; supports want Ghost Scepter.")),
        new Rule("silence", 2,
            new RoleText(null, "Много безмолвия — не начинайте драку первым, если вас могут заглушить до заклинаний.", "Lots of silences — don't start fights if they can silence you before you cast.",
                "Много безмолвия — развеивание (Manta, Lotus, Eul's).", "Lots of silences — dispels (Manta, Lotus, Eul's).")),
        new Rule("stun", 3,
            new RoleText(null, "Много контроля — держитесь дальше от врагов и не заходите в драку первым.", "Lots of disables — keep your distance and don't enter fights first.",
                "Много контроля — корам нужен BKB, саппортам — держаться дальше и брать Glimmer Cape или Force Staff.", "Lots of disables — cores want BKB, supports stay back and get Glimmer Cape or Force Staff."),
            new RoleText(Cores, "Много контроля — не заходите в драку первым: дождитесь, пока враги потратят оглушения.", "Lots of disables — don't enter fights first: wait until they've used their stuns.",
                "Много контроля — корам нужен BKB: заходите в драку, когда враги потратят оглушения.", "Lots of disables — cores want BKB: join fights once they've used their stuns."),
            new RoleText(Supports, "Много контроля — держитесь дальше от врагов: саппорта ловят первым.", "Lots of disables — stay back: supports get caught first.",
                "Много контроля — держитесь дальше и берите Glimmer Cape или Force Staff.", "Lots of disables — stay back and get Glimmer Cape or Force Staff.")),
        new Rule("mobility", 2,
            new RoleText(null, "Мобильные герои — нужен надёжный контроль.", "Mobile heroes — you need reliable control.")),
        new Rule("passive_reliant", 1,
            new RoleText(null, "Зависят от пассивных способностей — эффекты Break (отключение пассивок) сильно их ослабляют.", "Rely on passives — Break effects (which disable passives) weaken them a lot.",
                "Зависят от пассивок — Break (Silver Edge).", "Rely on passives — Break (Silver Edge).")),
        new Rule("push", 2,
            new RoleText(null, "Сильный пуш — не оставляйте линии и вышки без защиты.", "Strong push — don't leave lanes and towers undefended.")),
        new Rule("global", 1,
            new RoleText(null, "Глобальное присутствие — враг может появиться в любой драке.", "Global presence — the enemy can join any fight.")),
        new Rule("spell_immunity", 1,
            new RoleText(null, "Защита от магии — рассчитывайте на физический урон и контроль.", "Spell immunity — rely on physical damage and control.")),
    };

    /// <summary>Текст правила для роли: сначала по роли, иначе общий; null — строки для этого режима нет.</summary>
    private static (string Ru, string En)? Pick(Rule rule, Position? role, bool itemAdvice)
    {
        var text = role is Position r && rule.ByRole.FirstOrDefault(t => t.For != null && t.For.Contains(r)) is { } byRole ? byRole : rule.General;
        if (itemAdvice && text.ItemRu != null && text.ItemEn != null) return (text.ItemRu, text.ItemEn);
        return text.Ru != null && text.En != null ? (text.Ru, text.En) : null;
    }

    /// <summary>Вероятные позиции соперников по линии для вашей позиции.</summary>
    public static IReadOnlyList<Position> LaneOpponentPositions(Position mine) => mine switch
    {
        Position.Carry or Position.HardSupport => new[] { Position.Offlane, Position.SoftSupport },
        Position.Offlane or Position.SoftSupport => new[] { Position.Carry, Position.HardSupport },
        _ => new[] { Position.Mid }
    };

    /// <param name="mine">Позиция игрока — для соперников по линии.</param>
    /// <param name="roleKnown">Роль игрока известна: строки адресуются ей; иначе — общий текст.</param>
    /// <param name="itemAdvice">Можно советовать предметы против состава врага (только режим «Тренировка», см. ComplianceGate).</param>
    public static Briefing Build(IReadOnlyList<Hero> enemies, Position mine, int maxLines = 6, bool roleKnown = false, bool itemAdvice = false)
    {
        var targets = LaneOpponentPositions(mine);
        var lane = enemies.Where(h => h.Positions.Count > 0 && targets.Contains(h.Positions[0])).ToList();
        if (lane.Count == 0) lane = enemies.Where(h => h.Positions.Any(targets.Contains)).Take(targets.Count).ToList();

        var lines = new List<BriefLine>();
        Position? role = roleKnown ? mine : null;
        foreach (var rule in Rules)
        {
            var heroes = enemies.Where(h => h.Has(rule.Trait)).ToList();
            if (heroes.Count >= rule.MinHeroes && Pick(rule, role, itemAdvice) is { } text) lines.Add(new BriefLine(text.Ru, text.En, heroes));
        }
        var early = enemies.Where(h => h.Has("early_game")).ToList();
        var late = enemies.Where(h => h.Has("late_game")).ToList();
        if (early.Count > 0 && late.Count > 0)
            // две строки рядом («до 15 минут аккуратно» и «закончите раньше») спорили бы — одна общая
            lines.Add(new BriefLine("У врагов есть и сильные в начале, и сильные в конце — переживите первые 15 минут без лишних смертей и старайтесь закончить до их больших предметов.",
                "The enemy has both early and late heroes — survive the first 15 minutes without needless deaths and try to end before their big items.",
                early.Concat(late).DistinctBy(h => h.Id).ToList()));
        else if (early.Count > 0)
            lines.Add(new BriefLine("Сильны в начале — до 15 минут играйте аккуратно.", "Strong early — play carefully until 15 minutes.", early));
        else if (late.Count > 0)
            lines.Add(new BriefLine("Сильны в поздней игре — старайтесь закончить раньше.", "Strong late — try to end earlier.", late));

        return new Briefing(lane.Take(targets.Count).ToList(), lines.OrderByDescending(l => l.Heroes.Count).Take(maxLines).ToList());
    }
}
