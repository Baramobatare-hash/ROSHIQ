namespace Roshiq.Recommendations;

/// <summary>Показатель, который сильнее всего утянул игрока вниз, и его значение (для подписи на карточке).</summary>
public sealed record RuinerReason(string Metric, double Value);

/// <summary>
/// Итог: игрок, его роль (кор или саппорт), вклад (меньше нуля — хуже типичного для роли в этом матче;
/// −1 — провал во всём, +1 — лучше всех во всём) и главные причины.
/// </summary>
public sealed record RuinerResult(ScoreRow Ally, bool Core, double Score, IReadOnlyList<RuinerReason> Reasons);

/// <summary>
/// 0.37: «руинер матча» для карточки «Поделиться» — тот, кто из пятерых в команде игрока (включая самого игрока)
/// заметно провалился по цифрам OpenDota. Если явного провала нет, руинера нет (так и пишем на карточке).
///
/// Как считаем:
/// 1. Роль — по линии из OpenDota (на каждой линии кор — у кого больше добиваний, роумер — саппорт);
///    для неразобранных матчей — три самых богатых героя команды.
/// 2. Каждого сравниваем не местом в списке, а тем, насколько он отстаёт от типичного значения (медианы) своей роли
///    в этом матче (коры — с шестью корами, саппорты — с четырьмя саппортами): 5 смертей против 4 — почти ничего,
///    15 против 4 — провал. Отрыв по каждому показателю ограничен ±1, чтобы одна цифра не решала всё.
/// 3. Показатели с весами: смерти, KDA, участие в убийствах, урон по героям, GPM, XPM, добивания, урон по строениям;
///    у саппортов ещё помощь, лечение, станы и варды (если матч разобран).
/// 4. Лучший по вкладу в команде руинером не бывает никогда. Руинер — худший, если его вклад ниже
///    <see cref="MaxScore"/> (заметно хуже типичного для роли).
/// </summary>
public static class RuinerPick
{
    /// <summary>Короче — матч ничего не говорит об игроках (ливер, ранняя сдача).</summary>
    public const int MinDurationSec = 10 * 60;
    /// <summary>Вклад выше — игрок не провалился, а сыграл примерно как типичный игрок своей роли: руинера нет.</summary>
    public const double MaxScore = -0.15;

    private sealed record Ctx(double Minutes, int TeamKills);

    /// <summary>Floor — минимальный масштаб: при маленьких числах (1 смерть против 2) разница не раздувается.</summary>
    private sealed record Metric(string Key, double Weight, bool HigherIsBetter, double Floor, Func<ScoreRow, Ctx, double?> Get);

    private static readonly Metric[] CoreMetrics =
    {
        new("deaths", 2.0, false, 4, (p, _) => p.Deaths),
        new("kda", 1.5, true, 1, (p, _) => Kda(p)),
        new("kp", 1.0, true, 0.2, (p, c) => Kp(p, c)),
        new("damage", 1.5, true, 100, (p, c) => p.HeroDamage / c.Minutes),
        new("gpm", 1.5, true, 100, (p, _) => p.Gpm),
        new("xpm", 0.5, true, 100, (p, _) => p.Xpm),
        new("lh", 1.0, true, 1, (p, c) => p.LastHits / c.Minutes),
        new("tower", 0.5, true, 500, (p, _) => p.TowerDamage),
    };

    private static readonly Metric[] SupportMetrics =
    {
        new("deaths", 2.0, false, 4, (p, _) => p.Deaths),
        new("kda", 1.5, true, 1, (p, _) => Kda(p)),
        new("kp", 1.5, true, 0.2, (p, c) => Kp(p, c)),
        new("assists", 0.5, true, 5, (p, _) => p.Assists),
        new("xpm", 0.5, true, 100, (p, _) => p.Xpm),
        new("damage", 0.5, true, 100, (p, c) => p.HeroDamage / c.Minutes),
        new("heal", 0.5, true, 500, (p, _) => p.HeroHealing),
        new("stuns", 1.0, true, 10, (p, _) => p.Stuns),
        new("wards", 1.0, true, 3, (p, _) => p.Wards),
    };

    /// <summary>0.40: строка таблицы из ответа OpenDota (без предметов — для руинера они не нужны).</summary>
    public static ScoreRow Row(Roshiq.Data.MatchPlayer p) => new(p.HeroId, p.IsRadiant, p.IsYou, p.Name, p.Level, p.Kills, p.Deaths, p.Assists,
        p.NetWorth, p.LastHits, p.Denies, p.Gpm, p.Xpm, p.HeroDamage, p.TowerDamage, p.HeroHealing, new List<string>(), null,
        p.LaneRole, p.Roaming, p.Stuns, p.Wards);

    public static double Kda(ScoreRow p) => (p.Kills + p.Assists) / (double)Math.Max(1, p.Deaths);

    private static double Kp(ScoreRow p, Ctx c) => c.TeamKills > 0 ? (p.Kills + p.Assists) / (double)c.TeamKills : 0;

    /// <summary>Вклад всех пятерых в команде игрока (по возрастанию: первый — худший) или пусто, если таблицы нет.</summary>
    /// <param name="radiant">0.40: какая команда (для чужого матча); null — команда игрока (IsYou).</param>
    public static IReadOnlyList<RuinerResult> ScoreTeam(IReadOnlyList<ScoreRow> players, int durationSec, bool? radiant = null)
    {
        if (players.Count != 10 || durationSec < MinDurationSec) return Array.Empty<RuinerResult>();
        if ((radiant ?? players.FirstOrDefault(p => p.IsYou)?.IsRadiant) is not bool side) return Array.Empty<RuinerResult>();
        double minutes = durationSec / 60.0;
        int radiantKills = players.Where(p => p.IsRadiant).Sum(p => p.Kills), direKills = players.Where(p => !p.IsRadiant).Sum(p => p.Kills);
        Ctx CtxOf(ScoreRow p) => new(minutes, p.IsRadiant ? radiantKills : direKills);
        var cores = Cores(players);

        var scored = new List<RuinerResult>();
        foreach (var ally in players.Where(p => p.IsRadiant == side))
        {
            bool core = cores.Contains(ally);
            var group = players.Where(p => cores.Contains(p) == core).ToList();
            double sum = 0, weights = 0;
            var parts = new List<(double Contribution, Metric M, double Value)>();
            foreach (var m in core ? CoreMetrics : SupportMetrics)
            {
                if (m.Get(ally, CtxOf(ally)) is not double value) continue;
                var values = group.Select(p => m.Get(p, CtxOf(p))).ToList();
                if (values.Any(v => v == null)) continue; // показатель есть не у всех (неразобранный матч) — не учитываем
                double rel = Relative(value, values.Select(v => v!.Value).ToList(), m.HigherIsBetter, m.Floor);
                sum += rel * m.Weight;
                weights += m.Weight;
                parts.Add((rel * m.Weight, m, value));
            }
            var reasons = parts.Where(x => x.Contribution < 0).OrderBy(x => x.Contribution)
                .Take(2).Select(x => new RuinerReason(x.M.Key, x.Value)).ToList();
            scored.Add(new RuinerResult(ally, core, weights > 0 ? sum / weights : 0, reasons));
        }
        return scored.OrderBy(s => s.Score).ToList();
    }

    /// <summary>Руинер или null: нет таблицы матча, матч короче 10 минут или явно провалившегося нет.</summary>
    public static RuinerResult? Pick(IReadOnlyList<ScoreRow> players, int durationSec, bool? radiant = null)
    {
        var team = ScoreTeam(players, durationSec, radiant);
        if (team.Count < 2) return null;
        var worst = team[0];
        // лучший по вкладу (тот, кого игра скорее всего назвала бы MVP) руинером не бывает
        if (ReferenceEquals(worst, team[^1]) || worst.Score > MaxScore || worst.Reasons.Count == 0) return null;
        return worst;
    }

    /// <summary>
    /// Отрыв значения от медианы группы в долях масштаба (масштаб — медиана, но не меньше floor), ограничен ±1.
    /// Плюс — лучше типичного, минус — хуже.
    /// </summary>
    public static double Relative(double value, IReadOnlyList<double> group, bool higherIsBetter, double floor)
    {
        if (group.Count == 0) return 0;
        var sorted = group.OrderBy(v => v).ToList();
        double median = sorted.Count % 2 == 1 ? sorted[sorted.Count / 2] : (sorted[sorted.Count / 2 - 1] + sorted[sorted.Count / 2]) / 2;
        double scale = Math.Max(Math.Abs(median), floor);
        double rel = (value - median) / scale * (higherIsBetter ? 1 : -1);
        return Math.Clamp(rel, -1, 1);
    }

    /// <summary>
    /// Коры: по линии OpenDota (на линиях 1–3 — у кого больше добиваний, без роумеров), если у всей команды есть линия
    /// и получилось ровно три кора; иначе — три самых богатых героя команды.
    /// </summary>
    public static HashSet<ScoreRow> Cores(IReadOnlyList<ScoreRow> players)
    {
        var cores = new HashSet<ScoreRow>(ReferenceEqualityComparer.Instance as IEqualityComparer<ScoreRow> ?? EqualityComparer<ScoreRow>.Default);
        foreach (var team in players.GroupBy(p => p.IsRadiant))
        {
            var byLane = new List<ScoreRow>();
            if (team.All(p => p.LaneRole is >= 1 and <= 4))
                foreach (var lane in new[] { 1, 2, 3 })
                    if (team.Where(p => p.LaneRole == lane && !p.Roaming).OrderByDescending(p => p.LastHits).FirstOrDefault() is { } c)
                        byLane.Add(c);
            var chosen = byLane.Count == 3 ? byLane
                : team.OrderByDescending(p => p.NetWorth).ThenByDescending(p => p.LastHits).Take(3).ToList();
            foreach (var c in chosen) cores.Add(c);
        }
        return cores;
    }
}
