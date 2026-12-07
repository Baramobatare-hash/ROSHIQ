namespace Roshiq.Recommendations;

/// <summary>Показатель, по которому союзник оказался хуже всех, и его значение (для подписи на карточке).</summary>
public sealed record RuinerReason(string Metric, double Value);

/// <summary>Итог: кто из союзников сыграл хуже всех, насколько (0 — хуже всех во всём, 1 — лучше всех) и почему.</summary>
public sealed record RuinerResult(ScoreRow Ally, bool Core, double Score, IReadOnlyList<RuinerReason> Reasons);

/// <summary>
/// 0.36: «руинер матча» для карточки «Поделиться» — союзник, который сыграл хуже всех по всем доступным цифрам OpenDota.
/// Честность важнее остроты: игроков сравниваем внутри их роли (коры с корами, саппорты с саппортами обеих команд),
/// иначе «худшим» по золоту и добиваниям всегда был бы саппорт. Роль — по ценности героя внутри команды
/// (три самых богатых — коры). Если явного худшего нет, никого не называем.
/// </summary>
public static class RuinerPick
{
    /// <summary>Короче — матч ничего не говорит об игроках (ливер, ранняя сдача).</summary>
    public const int MinDurationSec = 15 * 60;
    /// <summary>Итог выше — игрок не провалился, а просто был чуть хуже остальных (например, тройка рядом с керри и мидером): руинера нет.</summary>
    public const double MaxScore = 0.3;
    /// <summary>Отрыв от следующего по слабости союзника: иначе выбор между двумя — монетка.</summary>
    public const double MinGap = 0.05;

    private sealed record Metric(string Key, double Weight, bool HigherIsBetter, Func<ScoreRow, Ctx, double> Get);

    private sealed record Ctx(double Minutes, int TeamKills);

    private static readonly Metric[] CoreMetrics =
    {
        new("deaths", 2.0, false, (p, _) => p.Deaths),
        new("kda", 1.5, true, (p, _) => Kda(p)),
        new("kp", 1.0, true, (p, c) => Kp(p, c)),
        new("damage", 1.5, true, (p, c) => p.HeroDamage / c.Minutes),
        new("gpm", 1.5, true, (p, _) => p.Gpm),
        new("xpm", 1.0, true, (p, _) => p.Xpm),
        new("lh", 1.0, true, (p, c) => p.LastHits / c.Minutes),
        new("tower", 0.5, true, (p, _) => p.TowerDamage),
    };

    private static readonly Metric[] SupportMetrics =
    {
        new("deaths", 2.0, false, (p, _) => p.Deaths),
        new("kda", 1.5, true, (p, _) => Kda(p)),
        new("kp", 1.5, true, (p, c) => Kp(p, c)),
        new("assists", 1.0, true, (p, _) => p.Assists),
        new("xpm", 1.0, true, (p, _) => p.Xpm),
        new("damage", 0.5, true, (p, c) => p.HeroDamage / c.Minutes),
        new("heal", 0.5, true, (p, _) => p.HeroHealing),
    };

    public static double Kda(ScoreRow p) => (p.Kills + p.Assists) / (double)Math.Max(1, p.Deaths);

    private static double Kp(ScoreRow p, Ctx c) => c.TeamKills > 0 ? (p.Kills + p.Assists) / (double)c.TeamKills : 0;

    /// <summary>Руинер среди союзников игрока или null: нет таблицы матча, матч короткий, явного худшего нет.</summary>
    public static RuinerResult? Pick(IReadOnlyList<ScoreRow> players, int durationSec)
    {
        if (players.Count != 10 || durationSec < MinDurationSec) return null;
        var me = players.FirstOrDefault(p => p.IsYou);
        if (me == null) return null;
        double minutes = durationSec / 60.0;
        int radiantKills = players.Where(p => p.IsRadiant).Sum(p => p.Kills), direKills = players.Where(p => !p.IsRadiant).Sum(p => p.Kills);
        Ctx CtxOf(ScoreRow p) => new(minutes, p.IsRadiant ? radiantKills : direKills);

        // коры — три самых богатых героя своей команды
        var cores = new HashSet<ScoreRow>(players.GroupBy(p => p.IsRadiant)
            .SelectMany(team => team.OrderByDescending(p => p.NetWorth).ThenByDescending(p => p.LastHits).Take(3)));

        var scored = new List<RuinerResult>();
        foreach (var ally in players.Where(p => p.IsRadiant == me.IsRadiant && !p.IsYou))
        {
            bool core = cores.Contains(ally);
            var group = players.Where(p => cores.Contains(p) == core).ToList();
            var metrics = core ? CoreMetrics : SupportMetrics;
            double sum = 0, weights = 0;
            var ranks = new List<(Metric M, double Rank, double Value)>();
            foreach (var m in metrics)
            {
                double value = m.Get(ally, CtxOf(ally));
                double rank = Rank(value, group.Select(p => m.Get(p, CtxOf(p))).ToList(), m.HigherIsBetter);
                sum += rank * m.Weight;
                weights += m.Weight;
                ranks.Add((m, rank, value));
            }
            // причины: где игрок хуже всех или почти хуже всех в своей роли, сначала самые весомые
            var reasons = ranks.Where(r => r.Rank <= 0.25)
                .OrderBy(r => r.Rank).ThenByDescending(r => r.M.Weight)
                .Take(2).Select(r => new RuinerReason(r.M.Key, r.Value)).ToList();
            scored.Add(new RuinerResult(ally, core, weights > 0 ? sum / weights : 0.5, reasons));
        }
        if (scored.Count == 0) return null;
        var ordered = scored.OrderBy(s => s.Score).ToList();
        var worst = ordered[0];
        if (worst.Score > MaxScore || worst.Reasons.Count == 0) return null;
        if (ordered.Count > 1 && ordered[1].Score - worst.Score < MinGap) return null;
        return worst;
    }

    /// <summary>Место значения среди группы: 0 — хуже всех, 1 — лучше всех (равные делят место).</summary>
    public static double Rank(double value, IReadOnlyList<double> group, bool higherIsBetter)
    {
        if (group.Count <= 1) return 0.5;
        int worse = 0, equal = 0;
        foreach (var g in group)
        {
            bool isWorse = higherIsBetter ? g < value : g > value;
            if (isWorse) worse++;
            else if (Math.Abs(g - value) < 1e-9) equal++;
        }
        equal = Math.Max(0, equal - 1); // само значение тоже в группе
        return (worse + equal / 2.0) / (group.Count - 1);
    }
}
