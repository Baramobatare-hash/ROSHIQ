using Roshiq.Core.Models;

namespace Roshiq.Recommendations;

/// <summary>Итог матча сразу после игры: что получилось и одна главная ошибка — по своей истории, без интернета.</summary>
/// <param name="Basis">Основание сравнения (ключ строки: bd_basis_hero_role / bd_basis_role / bd_basis_hero); null — сравнения нет.</param>
/// <param name="Story">Разбор по ходу матча (по времени) — из записи этого матча, работает с первой игры.</param>
/// <param name="RoleMismatch">Записанная роль не совпала с тем, как игрок фармил: сравнение идёт по фактической игре.</param>
public sealed record PostMatchSummary(MatchRecord Match, IReadOnlyList<Insight> Good, Insight? MainMistake, int Compared, string? Basis = null,
    IReadOnlyList<StoryPoint>? Story = null, bool RoleMismatch = false)
{
    public IReadOnlyList<StoryPoint> Timeline => Story ?? Array.Empty<StoryPoint>();
    public bool HasContent => Good.Count > 0 || MainMistake != null || Timeline.Count > 0 || PostMatch.Feedback(Match).Any;
}

/// <summary>
/// Как сработали подсказки в матче: что помогло (условие исчезло после подсказки), что пропущено
/// (условие осталось) и что было отложено до разбора.
/// </summary>
public sealed record TipFeedback(string? HelpedKey, int HelpedCount, string? MissedKey, int MissedCount,
    IReadOnlyList<DeferredMatchTip> Deferred, int DeferredMore)
{
    public bool HasFeedback => HelpedKey != null || MissedKey != null;
    public bool Any => HasFeedback || Deferred.Count > 0;
}

public static class PostMatch
{
    /// <summary>
    /// Самая частая сработавшая и самая частая пропущенная подсказка, плюс отложенные советы по времени игры.
    /// <paramref name="maxDeferred"/> — сколько отложенных показать сразу; остальные считаются в DeferredMore.
    /// </summary>
    public static TipFeedback Feedback(MatchRecord m, int maxDeferred = int.MaxValue)
    {
        static (string? Key, int Count) Top(Dictionary<string, int> d)
        {
            // при равенстве — по ключу, чтобы итог не зависел от порядка словаря
            var best = d.Where(kv => kv.Value > 0).OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).FirstOrDefault();
            return best.Value > 0 ? (best.Key, best.Value) : (null, 0);
        }
        var helped = Top(m.AlertsFollowed);
        var missed = Top(m.AlertsIgnored);
        var deferred = m.DeferredTips.Where(t => !string.IsNullOrWhiteSpace(t.Text)).OrderBy(t => t.Clock).ToList();
        int take = Math.Max(0, Math.Min(maxDeferred, deferred.Count));
        return new TipFeedback(helped.Key, helped.Count, missed.Key, missed.Count, deferred.Take(take).ToList(), deferred.Count - take);
    }

    /// <summary>Время совета в формате игровых часов.</summary>
    public static string DeferredLine(DeferredMatchTip t) => $"{Clock(Math.Max(0, t.Clock))} · {t.Text}";

    /// <summary>Короткие матчи (ливы, ремейки) не разбираем.</summary>
    public const int MinDurationSec = 10 * 60;

    public static bool Worth(MatchRecord m) => m.FromGsi && m.DurationSec >= MinDurationSec;

    /// <summary>Минимум надёжных значений показателя в выборке, чтобы сравнивать с «обычным».</summary>
    public const int MinValues = 3;

    /// <summary>
    /// Сравнение со своими матчами той же роли: сначала этот герой в этой роли (от 3 игр), иначе эта роль; другие роли — никогда.
    /// Роль неизвестна — только этот герой с неизвестной ролью. Каждый показатель сравнивается, только если у него
    /// не меньше 3 надёжных значений; иначе — только абсолютные пороги. Положительные пункты — в Good (до двух),
    /// самый важный отрицательный — MainMistake.
    /// </summary>
    public static PostMatchSummary Build(MatchRecord m, IEnumerable<MatchRecord> history, Func<string, string?>? itemName = null)
    {
        var all = history as IReadOnlyList<MatchRecord> ?? history.ToList();
        var summary = BuildCore(m, all, itemName);
        // главная ошибка не должна быть той же, что в прошлый раз, если есть другая почти такая же важная:
        // одинаковый совет после каждой игры перестают читать
        var prev = all.Where(h => h.Id != m.Id && h.FromGsi && h.StartedUtc < m.StartedUtc && Worth(h))
            .OrderByDescending(h => h.StartedUtc).FirstOrDefault();
        if (summary.MainMistake is { } main && prev != null
            && BuildCore(prev, all.Where(h => h.StartedUtc < prev.StartedUtc).ToList(), itemName).MainMistake?.Kind == main.Kind
            && Problems(summary).FirstOrDefault(b => b.Kind != main.Kind && b.Severity <= main.Severity + 1) is { } other)
            summary = summary with { MainMistake = other };
        return summary;
    }

    /// <summary>Все найденные проблемы матча (для выбора главной; в итог попадает одна).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PostMatchSummary, List<Insight>> ProblemsOf = new();
    private static IEnumerable<Insight> Problems(PostMatchSummary s) =>
        ProblemsOf.TryGetValue(s, out var list) ? list : Enumerable.Empty<Insight>();

    private static PostMatchSummary BuildCore(MatchRecord m, IReadOnlyList<MatchRecord> history, Func<string, string?>? itemName)
    {
        // роль в поиске и сыгранная роль могут не совпасть: сравниваем по тому, как игрок реально фармил
        bool core = MatchStory.PlaysCore(m);
        bool mismatch = MatchStory.RoleMismatch(m);
        Position? role = mismatch ? null : m.Position;
        // обрыв записи (не видели конец матча) — итоговые счётчики неполные, такие игры не берём в «обычное»
        var others = history.Where(h => h.Id != m.Id && h.DurationSec >= MinDurationSec && h.Ended != false).ToList();
        var pool = others.Where(h => h.HeroId == m.HeroId && (role == null || h.Position == role)).ToList();
        string? basis = role == null ? "bd_basis_hero" : "bd_basis_hero_role";
        if (pool.Count < MinValues && role != null)
        {
            pool = others.Where(h => h.Position == role).ToList();
            basis = "bd_basis_role";
        }
        if (pool.Count < MinValues) { pool.Clear(); basis = null; }

        var good = new List<Insight>();
        var bad = new List<Insight>();
        double minutes = Math.Max(1, m.DurationSec / 60.0);

        // --- смерти
        double deathsPer10 = m.Deaths / minutes * 10;
        if (pool.Count >= 3)
        {
            double avg = pool.Average(h => h.Deaths / Math.Max(1, h.DurationSec / 60.0) * 10);
            if (deathsPer10 >= avg * 1.4 && m.Deaths >= 6)
                bad.Add(new("deaths", -3 - (int)Math.Min(2, (deathsPer10 - avg) / Math.Max(0.5, avg)),
                    $"Смертей больше обычного: {m.Deaths} (обычно ~{avg * minutes / 10:0} за такую игру).{DeathPhase(m, true)}",
                    $"More deaths than usual: {m.Deaths} (usually ~{avg * minutes / 10:0} for this length).{DeathPhase(m, false)}"));
            else if (deathsPer10 <= avg * 0.6 && minutes >= 20 && !m.Partial)   // неполную запись за «мало смертей» не хвалим
                good.Add(new("deaths", 2, $"Мало смертей: {m.Deaths} — заметно реже обычного.", $"Few deaths: {m.Deaths} — clearly fewer than usual."));
        }
        else if (m.Deaths >= 10)
            bad.Add(new("deaths", -3, $"Много смертей: {m.Deaths}.{DeathPhase(m, true)}", $"Many deaths: {m.Deaths}.{DeathPhase(m, false)}"));

        // --- добивания к 10-й минуте
        var lh10 = m.LastHitsAt(600);
        var poolLh = pool.Select(h => h.LastHitsAt(600)).Where(v => v != null).Select(v => v!.Value).ToList();
        int? target = MatchReviewBuilder.LastHitTarget(m.Position);
        if (lh10 is int lh && core)
        {
            if (poolLh.Count >= MinValues)
            {
                double avg = poolLh.Average();
                if (lh >= avg * 1.2 && lh >= 30)
                    good.Add(new("lh10", 2, $"Сильная линия: {lh} добиваний к 10-й минуте (обычно ~{avg:0}).", $"Strong lane: {lh} last hits by 10:00 (usually ~{avg:0})."));
                else if (lh <= avg * 0.75)
                    bad.Add(new("lh10", -2, $"Слабая линия: {lh} добиваний к 10-й минуте при обычных ~{avg:0}.", $"Weak lane: {lh} last hits by 10:00 vs usual ~{avg:0}."));
            }
            else if ((role != null ? target : MatchReviewBuilder.LastHitTarget(Position.Carry)) is int t && lh < t * 0.7)
                bad.Add(new("lh10", -2, $"Мало добиваний: {lh} к 10-й минуте (ориентир — {t}).", $"Few last hits: {lh} by 10:00 (target {t})."));
        }

        // --- доход
        var poolGpm = pool.Where(h => h.Gpm > 0).Select(h => (double)h.Gpm).ToList();
        if (poolGpm.Count >= MinValues && m.Gpm > 0)
        {
            double avg = poolGpm.Average();
            if (avg > 0 && m.Gpm >= avg * 1.15)
                good.Add(new("gpm", 1, $"Хороший фарм: {m.Gpm} золота в минуту (обычно ~{avg:0}).", $"Good farm: {m.Gpm} GPM (usually ~{avg:0})."));
            else if (avg > 0 && m.Gpm <= avg * 0.8 && core)
                bad.Add(new("gpm", -1, $"Фарм ниже обычного: {m.Gpm} золота в минуту (обычно ~{avg:0}).", $"Farm below usual: {m.Gpm} GPM (usually ~{avg:0})."));
        }

        // --- участие (KDA)
        double kda = (m.Kills + m.Assists) / Math.Max(1.0, m.Deaths);
        if (pool.Count >= 3)
        {
            double avg = pool.Average(h => (h.Kills + h.Assists) / Math.Max(1.0, h.Deaths));
            if (kda >= avg * 1.4 && kda >= 3)
                good.Add(new("kda", 2, $"Отличное участие: {m.Kills}/{m.Deaths}/{m.Assists} — лучше вашего обычного.", $"Great impact: {m.Kills}/{m.Deaths}/{m.Assists} — above your usual."));
        }
        else if (kda >= 4)
            good.Add(new("kda", 1, $"Хорошее участие: {m.Kills}/{m.Deaths}/{m.Assists}.", $"Good impact: {m.Kills}/{m.Deaths}/{m.Assists}."));

        // --- ключевые предметы быстрее/медленнее своего обычного
        var timing = ItemTimingDelta(m, pool, itemName);
        if (timing is { } td)
        {
            if (td.Delta <= -120)
                good.Add(new("item", 1, $"{td.Name} на {-td.Delta / 60} мин раньше обычного ({Clock(td.Yours)}).", $"{td.Name} {-td.Delta / 60} min earlier than usual ({Clock(td.Yours)})."));
            else if (td.Delta >= 240)
                bad.Add(new("item", -2, $"{td.Name} на {td.Delta / 60} мин позже обычного ({Clock(td.Yours)}) — посмотрите, где терялось время.", $"{td.Name} {td.Delta / 60} min later than usual ({Clock(td.Yours)}) — check where time was lost."));
        }

        // --- смерти без телепорта и с большим золотом
        int noTp = GoalEngine.DeathsWithoutTeleport(m);
        string tpFrom = Clock(CoachThresholds.NoTpAfterSeconds);
        if (noTp >= 3)
            bad.Add(new("no_tp", -2, $"Смертей без ТП после {tpFrom}: {noTp}. С ТП можно было быстрее вернуться на линию или успеть на помощь.", $"Deaths without a TP after {tpFrom}: {noTp}. With a TP you'd get back to lane or help faster."));
        const int rich = CoachThresholds.GoldAtRiskHigh;
        int richDeaths = m.DeathEvents.Count(d => d.GoldAtRisk >= rich);
        if (richDeaths >= 2)
            bad.Add(new("gold_risk", -2, $"Смертей с {rich}+ золота при себе: {richDeaths}. Покупайте компонент, как только на него хватает.", $"Deaths carrying {rich}+ gold: {richDeaths}. Buy a component as soon as you can afford it."));

        // --- проигнорированные подсказки
        if (m.AlertsIgnored.Count > 0)
        {
            var (key, count) = m.AlertsIgnored.OrderByDescending(kv => kv.Value).First();
            if (count >= 3)
                bad.Add(new("ignored", -1, $"Подсказка «{AlertName(key, true)}» висела без реакции {count} раз.", $"The “{AlertName(key, false)}” tip was ignored {count} times."));
        }

        // --- разбор по ходу матча: провалы дохода, простои, золото без покупок, где и как умирал
        var story = MatchStory.Build(m);
        foreach (var p in story)
        {
            // «много смертей без телепорта/с золотом» уже есть выше — зону и серию добавляем как отдельные проблемы
            if (p.Insight.Severity < 0) bad.Add(p.Insight);
            else if (p.Insight.Severity > 0) good.Add(p.Insight);
        }

        if (good.Count == 0 && m.Result == MatchResult.Win)
            good.Add(new("win", 1, "Победа — отличная работа.", "A win — well played."));

        var ordered = bad.OrderBy(b => b.Severity).ToList();
        var summary = new PostMatchSummary(m, good.OrderByDescending(g => g.Severity).Take(2).ToList(), ordered.FirstOrDefault(), pool.Count, basis,
            story, mismatch);
        ProblemsOf.AddOrUpdate(summary, ordered);
        return summary;
    }

    /// <summary>One concrete next-game action tied to the observed main issue.</summary>
    public static Insight NextGoal(PostMatchSummary summary)
    {
        // 0.33.2: цель — с цифрой из этого матча и одной из нескольких формулировок (выбор стабилен для матча):
        // одинаковый текст после каждой игры перестают читать
        var m = summary.Match;
        var kind = summary.MainMistake?.Kind;
        var variants = GoalVariants(kind) ?? new[] { MissedGoal(Feedback(m).MissedKey) };
        var (ru, en) = variants[StableIndex(m.MatchId ?? m.Id, variants.Length)];
        if (GoalTarget(kind, m) is { } t) { ru = t.Ru + " " + ru; en = t.En + " " + en; }
        return new Insight("next_goal", 0, ru, en);
    }

    /// <summary>Индекс варианта по номеру матча: один и тот же матч — всегда та же формулировка, разные матчи — разные.</summary>
    internal static int StableIndex(string key, int count)
    {
        if (count <= 1) return 0;
        uint h = 2166136261;
        foreach (char ch in key) h = (h ^ ch) * 16777619;
        return (int)(h % (uint)count);
    }

    /// <summary>Измеримая планка из цифр этого матча (выполнимая: не «идеально», а заметно лучше).</summary>
    private static (string Ru, string En)? GoalTarget(string? kind, MatchRecord m)
    {
        switch (kind)
        {
            case "deaths" when m.Deaths >= 4:
            {
                int t = Math.Max(2, (int)Math.Round(m.Deaths * 2 / 3.0));
                return ($"Цель — не больше {t} смертей (в этом матче {m.Deaths}).", $"Goal: at most {t} deaths (this match: {m.Deaths}).");
            }
            case "lh10" when m.LastHitsAt(GamePhases.LaneEnd) is int lh:
            {
                int t = lh + Math.Max(5, lh / 5);
                if (MatchReviewBuilder.LastHitTarget(m.Position) is int cap && lh < cap) t = Math.Min(t, cap);
                return ($"Цель — {t}+ добиваний к 10:00 (было {lh}).", $"Goal: {t}+ last hits by 10:00 (this match: {lh}).");
            }
            case "gpm" when m.Gpm > 0:
            {
                int t = (int)Math.Ceiling(m.Gpm * 1.1 / 10) * 10;
                return ($"Цель — {t}+ золота в минуту (было {m.Gpm}).", $"Goal: {t}+ GPM (this match: {m.Gpm}).");
            }
            case "no_tp" when GoalEngine.DeathsWithoutTeleport(m) is int n and >= 2:
                return ($"Цель — не больше {n / 2} смертей без ТП (было {n}).", $"Goal: at most {n / 2} deaths without a TP (this match: {n}).");
            case "gold_risk" when m.DeathEvents.Count(d => d.GoldAtRisk >= CoachThresholds.GoldAtRiskHigh) is int r and > 0:
                return ($"Цель — ни одной смерти с {CoachThresholds.GoldAtRiskHigh}+ золота (было {r}).",
                    $"Goal: zero deaths carrying {CoachThresholds.GoldAtRiskHigh}+ gold (this match: {r}).");
            case "death_chain":
                return ("Цель — ни одной смерти в течение минуты после своей прошлой смерти.", "Goal: no death within a minute of your previous one.");
            default:
                return null;
        }
    }

    /// <summary>Несколько способов добиться одной и той же цели — чтобы совет не повторялся слово в слово.</summary>
    private static (string Ru, string En)[]? GoalVariants(string? kind) => kind switch
    {
        "deaths" => new[]
        {
            ("Перед тем как идти вперёд, посчитайте врагов на мини-карте: если 2–3 не видно, не заходите дальше реки без союзников.", "Before moving forward, count enemies on the minimap: if 2–3 are missing, don't go past the river without allies."),
            ("Фармите ту часть карты, которая ближе к вашим вышкам и под вашими вардами; если на мини-карте врагов не видно — в тёмные зоны только с командой.", "Farm the part of the map near your towers and under your wards; enter dark areas only with your team."),
            ("Каждые 5–10 секунд проверяйте на мини-карте, где враги, а когда они пропали — отходите первым, не дожидаясь, пока они появятся рядом.", "Glance at the minimap every 5–10 seconds, and when enemies disappear, back off first instead of waiting for them to show up."),
        },
        "lh10" => new[]
        {
            ("Бейте крипа, когда у него здоровья на один ваш удар, и не тратьте удары на героя без причины — так к 10:00 добиваний будет больше.", "Hit a creep when it has one hit of HP left, and don't waste hits on the hero without a reason — you'll have more last hits by 10:00."),
            ("Держите волну у своей вышки: под ней добивать безопаснее и проще, а враг вынужден подходить ближе. Сверьте добивания к 10:00 после игры.", "Keep the wave near your tower: last-hitting is safer and easier there, and the enemy has to come closer. Check your last hits at 10:00 after the game."),
            ("Если на линии тяжело — в паузах между волнами забирайте ближайший лагерь леса, а не стойте без дела: до 10:00 каждая минута фарма на счету.", "If the lane is hard, take the nearest jungle camp between waves instead of standing idle: every minute of farm before 10:00 counts."),
        },
        "gpm" => new[]
        {
            ("После каждой драки выбирайте ближайший безопасный источник фарма, чтобы сократить простой.", "After each fight, choose the nearest safe farm source to cut idle time."),
            ("Планируйте маршрут: линия → лагерь → лагерь → следующая линия; ни одной пустой прогулки через карту.", "Plan a route: lane → camp → camp → next lane; no empty walks across the map."),
            ("Пока нет драки, держите в голове одну цель фарма — ближайшую волну или лагерь — и сразу идите к ней.", "When there's no fight, always have one farm target in mind — the nearest wave or camp — and go straight to it."),
        },
        "item" => new[]
        {
            ("Заранее выберите ключевой предмет и после игры сравните время его покупки с этим матчем.", "Choose a key item in advance and compare its purchase time with this match after the game."),
            ("Не покупайте лишнего до ключевого предмета: каждая промежуточная покупка отодвигает его.", "Skip extra purchases before your key item: every detour pushes it back."),
            ("Отметьте минуту, к которой хотите собрать ключевой предмет, и проверяйте по ходу игры, успеваете ли.", "Pick the minute you want your key item by, and check during the game whether you're on track."),
        },
        "no_tp" => new[]
        {
            ("Перед выходом с базы проверяйте наличие свитка телепорта.", "Check that you have a teleport scroll before leaving base."),
            ("Купите свиток телепорта сразу после того, как использовали прошлый, — пока не забыли.", "Buy a new scroll right after using the old one, before you forget."),
            ("Держите в запасе 100 золота на свиток телепорта и не тратьте их на мелочи.", "Always keep 100 gold for a TP and don't spend it on small stuff."),
        },
        "gold_risk" => new[]
        {
            ("Перед дракой проверяйте запас золота и покупайте запланированные компоненты.", "Before fighting, check your gold and buy planned components."),
            ("Как только золота хватает на компонент — купите его и отправьте курьером, даже если до полного предмета далеко.", "As soon as you can afford a component, buy it and courier it, even if the full item is far away."),
            ("Идёте в опасную зону с большим запасом золота — сначала потратьте его в лавке у реки или курьером.", "Heading into danger with lots of gold? Spend it first via the side shop or courier."),
        },
        "ignored" => new[] { ("Если подсказка была полезна — выполняйте её сразу, как увидели; если нет — сделайте её реже в настройках.", "If a tip is useful, act on it as soon as you see it; if not, make it less frequent in settings.") },
        "farm_drop" => new[]
        {
            ("Когда драк нет, сразу идите на линию или в лес: доход не должен падать от отрезка к отрезку.", "When there is no fight, go straight to a lane or camp: income should not drop between stretches."),
            ("После каждого выигранного или проигранного эпизода первым делом найдите ближайшую волну.", "After every won or lost fight, first find the nearest wave."),
        },
        "stall" => new[]
        {
            ("Между драками всегда есть волна или лагерь: если драки нет в ближайшие 20–30 секунд — идите фармить.", "Between fights there is always a wave or a camp: if no fight is coming in the next 20–30 seconds, go farm."),
            ("Не ждите команду на месте: стойте на волне или в лесу рядом с ней и подходите, когда драка начинается.", "Don't wait for your team standing still: farm a wave or camp nearby and join when the fight starts."),
        },
        "gold_hold" => new[] { ("Копите на дорогой предмет частями: каждый готовый компонент (например, Ogre Axe для BKB) покупайте и отправляйте курьером сразу — при смерти теряется только золото, а не предметы.", "Save for big items in parts: buy and courier each component as soon as you can (e.g. Ogre Axe for BKB) — on death you lose gold, not items.") },
        "death_zone" => new[]
        {
            ("Перед тем как идти туда, где умирали чаще всего, проверьте мини-карту и видимость.", "Before going where you died most, check the minimap and vision."),
            ("Поставьте или попросите вард рядом с местом, где умирали чаще всего.", "Place or ask for a ward near the spot where you died most."),
        },
        "death_chain" => new[]
        {
            ("После смерти не возвращайтесь в драку в одиночку — дождитесь команды.", "After dying, do not rejoin the fight alone — wait for your team."),
            ("После возрождения сначала посмотрите, где враги и сколько их, и только потом решайте, куда идти.", "After respawning, first check where the enemies are and how many, then decide where to go."),
        },
        "no_buyback" => new[] { ("После 30-й минуты держите золото на выкуп перед важной дракой.", "After minute 30, keep buyback gold before an important fight.") },
        "benchmark" or "lane" => new[] { ("Сравните добивания к 10:00 в следующей игре с этим матчем.", "Compare last hits at 10:00 next game with this match.") },
        _ => null,
    };

    /// <summary>Главной ошибки нет — цель берём из подсказки, которую чаще всего пропускали.</summary>
    private static (string Ru, string En) MissedGoal(string? alertKey) => alertKey switch
    {
        MatchAlerts.NoTeleport => ("Перед выходом с базы проверяйте наличие свитка телепорта.", "Check that you have a teleport scroll before leaving base."),
        MatchAlerts.NoBuyback => ("После 30-й минуты держите золото на выкуп перед важными драками.", "After minute 30, keep buyback gold before important fights."),
        MatchAlerts.ItemsInStash or MatchAlerts.WardsInStash => ("После каждой покупки сразу отправляйте курьера.", "Send the courier right after every purchase."),
        MatchAlerts.UnspentGold => ("Перед дракой тратьте накопленное золото на запланированные компоненты.", "Before a fight, spend saved gold on planned components."),
        _ => ("Выберите одну цель перед игрой и после матча проверьте, удалось ли её выполнить.", "Choose one goal before the game and check it after the match.")
    };

    /// <summary>
    /// Самый заметный ключевой предмет: разница с вашим медианным временем на этом герое в этой роли (сек).
    /// Только точные тайминги — увиденные после пропуска данных не сравниваются.
    /// </summary>
    private static (string Name, int Yours, int Delta)? ItemTimingDelta(MatchRecord m, IReadOnlyList<MatchRecord> pool, Func<string, string?>? itemName)
    {
        (string, int, int)? best = null;
        foreach (var (key, yours) in m.ExactItemTimings)
        {
            if (MatchRecorder.IgnoredItems.Contains(key) || MatchRecorder.IsRecipe(key) || yours < 600) continue;
            if (MatchStats.Benchmark(pool, m, key) is not { SameHero: true } bench) continue;
            int delta = yours - bench.AvgSec;
            if (best == null || Math.Abs(delta) > Math.Abs(best.Value.Item3))
                best = (itemName?.Invoke(key) is { Length: > 0 } n ? n : Pretty(key), yours, delta);
        }
        return best;
    }

    private static string DeathPhase(MatchRecord m, bool ru)
    {
        if (m.DeathEvents.Count < 4) return "";
        var groups = m.DeathEvents.GroupBy(d => (int)GamePhases.Of(d.Clock)).OrderByDescending(g => g.Count()).First();
        if (groups.Count() * 2 < m.DeathEvents.Count) return "";
        string phase = groups.Key switch
        {
            0 => ru ? "на линии (до 10 мин)" : "in lane (before 10:00)",
            1 => ru ? "в середине игры (10–25 мин)" : "mid game (10–25 min)",
            _ => ru ? "в поздней игре (после 25 мин)" : "late game (after 25 min)"
        };
        return ru ? $" Больше всего — {phase}: {groups.Count()} из {m.DeathEvents.Count}." : $" Most of them {phase}: {groups.Count()} of {m.DeathEvents.Count}.";
    }

    public static string AlertName(string key, bool ru) => key switch
    {
        MatchAlerts.NoTeleport => ru ? "нет телепорта" : "no teleport",
        MatchAlerts.NoBuyback => ru ? "не хватает на выкуп" : "can't buy back",
        MatchAlerts.ItemsInStash => ru ? "предметы в тайнике" : "items in stash",
        MatchAlerts.WardsInStash => ru ? "варды в тайнике" : "wards in stash",
        MatchAlerts.UnspentGold => ru ? "много золота" : "unspent gold",
        _ => key
    };

    private static string Pretty(string itemKey)
    {
        var s = itemKey.StartsWith("item_", StringComparison.Ordinal) ? itemKey[5..] : itemKey;
        return string.Join(' ', s.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
    }

    private static string Clock(int s) => $"{s / 60}:{s % 60:00}";
}
