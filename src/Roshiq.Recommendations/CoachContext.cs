using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Roshiq.Core.Models;

namespace Roshiq.Recommendations;

/// <summary>
/// 0.33.0: «личный тренер» для ИИ-разбора. Кроме фактов одного матча нейросеть получает короткую выжимку истории
/// игрока: его обычные цифры на этой роли и герое, повторяющиеся ошибки, текущую цель и прошлые задания ИИ —
/// чтобы сравнивать игрока с ним самим, вести длинную тему и не повторять один и тот же совет.
/// Только цифры и выводы: без ников, Steam ID, ID игроков и номеров матчей. Размер — до ~3 КБ JSON.
/// </summary>
public static class CoachContext
{
    /// <summary>Сколько прошлых матчей учитывать.</summary>
    public const int MaxMatches = 20;
    /// <summary>Предел размера выжимки (символов JSON без \u-экранирования).</summary>
    public const int MaxJsonChars = 3000;
    /// <summary>Строка-задание в ответе ИИ (v8). Сервер пишет её так же — по ней вырезаются прошлые задания.</summary>
    public const string TaskMarker = "Задание на следующую игру";

    /// <summary>Заголовки строки-задания: новый (v8), старый (v7) и английские.</summary>
    private static readonly string[] TaskMarkers = { TaskMarker, "В следующей игре", "Task for the next game", "Next game" };
    private static readonly string[] MistakeMarkers = { "Главное", "Главные ошибки", "Main points", "Main mistakes", "Main" };
    private static readonly string[] AllHeaders =
    {
        "Прошлое задание", "Главное", "Главные ошибки", "Что получилось", TaskMarker, "В следующей игре",
        "Previous task", "Main points", "Main mistakes", "Main", "What went well", "Task for the next game", "Next game",
    };

    private static readonly JsonSerializerOptions JsonOut = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// Собрать выжимку истории для разбора <paramref name="review"/>. null — истории нет (первый матч или нет данных).
    /// </summary>
    /// <param name="history">Все матчи игрока (любой порядок). Текущий матч ищется по номеру и в выжимку не входит.</param>
    /// <param name="reviewOf">Сохранённый разбор по номеру матча (для прошлых ответов ИИ), если есть.</param>
    /// <param name="goal">Текущая цель (<see cref="GoalStore.Active"/>).</param>
    /// <param name="itemName">Название предмета для цели «предмет к минуте».</param>
    public static Dictionary<string, object?>? Build(MatchReview review, IReadOnlyList<MatchRecord> history,
        Func<string, MatchReview?>? reviewOf = null, CoachGoal? goal = null, Func<string, string>? itemName = null)
    {
        if (reviewOf != null)
        {
            // разбор каждого прошлого матча нужен дважды (факты и прошлые задания) — читать с диска один раз
            var raw = reviewOf;
            var memo = new Dictionary<string, MatchReview?>(StringComparer.Ordinal);
            reviewOf = id => memo.TryGetValue(id, out var v) ? v : memo[id] = raw(id);
        }
        var cur = string.IsNullOrEmpty(review.MatchId) ? null : history.FirstOrDefault(m => m.MatchId == review.MatchId);
        var past = PastMatches(review, history);
        if (past.Count == 0) return null;

        var now = Current.Of(review, cur);
        // 0.33.2: факты прошлых матчей — из записи, а чего в записи нет (матч сыгран без ROSHIQ) — из сохранённого
        // разбора и подробной записи OpenDota: добивания к 10:00, смерти до 10:00, роль
        var facts = past.Select(m => PastFacts.Of(m, SafeReview(reviewOf, m.MatchId))).ToList();
        var c = new Dictionary<string, object?> { ["matches_considered"] = past.Count };

        // ---- обычные цифры игрока: на этой роли (если 3+ матча), иначе по всем
        var rolePool = now.Position == null ? new List<PastFacts>() : facts.Where(f => f.Position == now.Position).ToList();
        var role = rolePool.Count >= 3
            ? Baseline(rolePool, now, "твои матчи на роли " + MatchAiFacts.RoleName(now.Position))
            : Baseline(facts, now, "все твои матчи (на этой роли меньше 3)");
        if (role != null) c["role_baseline"] = role;
        if (now.HeroId > 0)
        {
            var heroPool = facts.Where(f => f.M.HeroId == now.HeroId).ToList();
            if (heroPool.Count >= 3 && Baseline(heroPool, now, "твои матчи на этом герое") is { } hero) c["hero_baseline"] = hero;
        }
        if (Coverage(facts) is { } cov) c["data_coverage"] = cov;

        // ---- повторяющиеся ошибки (по прошлым матчам) и была ли ошибка в этом
        var recurring = PlayerReport.Recurring(past, MaxMatches, 3);
        if (recurring.Count > 0)
            c["recurring_mistakes"] = recurring.Select(s =>
            {
                var t = $"{s.Ru}: в {s.Count} из {s.Of} последних матчей";
                if (s.Trend < 0) t += ", в последних играх реже";
                else if (s.Trend > 0) t += ", в последних играх чаще";
                bool? here = cur != null ? PlayerReport.HasMistake(s.Kind, cur, past) : null;
                here ??= now.HasMistake(s.Kind);
                return t + (here == true ? "; в этом матче — да" : here == false ? "; в этом матче — нет" : "; в этом матче — нет данных");
            }).ToList();

        // ---- текущая цель
        if (goal != null && !goal.Closed)
        {
            var g = new Dictionary<string, object?>
            {
                ["goal"] = GoalName(goal, itemName),
                ["progress"] = $"выполнено {goal.Achieved} из {GoalEngine.AchieveToClose}, попыток {goal.Results.Count} из {GoalEngine.MaxAttempts}",
            };
            if (goal.FromMatchId == review.MatchId) g["this_match"] = "цель поставлена по ошибкам этого матча";
            else if (goal.Results.FirstOrDefault(r => r.MatchId == review.MatchId) is { } res)
                g["this_match"] = (res.Achieved ? "выполнена" : "не выполнена") + $" (значение {res.Value})";
            else if (cur != null && cur.StartedUtc >= goal.CreatedUtc && GoalEngine.Evaluate(goal, cur) is { } ev)
                g["this_match"] = (ev.Achieved ? "выполнена" : "не выполнена") + $" (значение {ev.Value})";
            c["current_goal"] = g;
        }

        // ---- прошлые задания ИИ (новые сначала) и главные ошибки последнего разбора
        if (reviewOf != null)
        {
            var tasks = new List<string>();
            string? lastMistakes = null;
            bool first = true;
            for (int i = 0; i < past.Count && tasks.Count < 3; i++)
            {
                var id = past[i].MatchId;
                if (string.IsNullOrEmpty(id)) continue;
                MatchReview? pr;
                try { pr = reviewOf(id); } catch { pr = null; }
                if (pr?.AiText is not { } ai || string.IsNullOrWhiteSpace(ai)) continue;
                if (ExtractTask(ai) is { } task) tasks.Add($"{Ago(i + 1)}: {task}");
                if (first) { lastMistakes = ExtractMistakes(ai); first = false; }
            }
            if (tasks.Count > 0) c["previous_ai_tasks"] = tasks;
            if (lastMistakes != null) c["previous_ai_mistakes"] = lastMistakes;
        }

        // ---- тренд: последние 5 против предыдущих 5
        if (Trend(facts, now.Position) is { } trend) c["trend"] = trend;

        if (c.Count <= 1) return null;   // кроме числа матчей сказать нечего
        Shrink(c);
        return c;
    }

    /// <summary>JSON выжимки без \u-экранирования кириллицы (так её считает и сервер).</summary>
    public static string ToJson(IReadOnlyDictionary<string, object?> coach) => JsonSerializer.Serialize(coach, JsonOut);

    /// <summary>Прошлые матчи для выжимки: до текущего, не короче 10 минут, новые первыми, не больше <see cref="MaxMatches"/>.</summary>
    public static List<MatchRecord> PastMatches(MatchReview review, IReadOnlyList<MatchRecord> history)
    {
        var cur = string.IsNullOrEmpty(review.MatchId) ? null : history.FirstOrDefault(m => m.MatchId == review.MatchId);
        return history
            .Where(m => !ReferenceEquals(m, cur) && (string.IsNullOrEmpty(review.MatchId) || m.MatchId != review.MatchId)
                        && m.DurationSec >= PostMatch.MinDurationSec && (cur == null || m.StartedUtc < cur.StartedUtc))
            .OrderByDescending(m => m.StartedUtc).Take(MaxMatches).ToList();
    }

    private static MatchReview? SafeReview(Func<string, MatchReview?>? reviewOf, string? matchId)
    {
        if (reviewOf == null || string.IsNullOrEmpty(matchId)) return null;
        try { return reviewOf(matchId); } catch { return null; }
    }

    // ------------------------------------------------------------------ прошлый матч

    /// <summary>Что известно о прошлом матче: запись главнее, затем сохранённый разбор, затем подробная запись OpenDota.</summary>
    private sealed record PastFacts(MatchRecord M, Position? Position, int? Lh10, int? Deaths10)
    {
        public static PastFacts Of(MatchRecord m, MatchReview? r)
        {
            int? d10 = CoachContext.Deaths10(m) ?? m.DeathsBefore10;
            if (d10 == null && r is { Parsed: true } && r.Timeline.Count > 0 && r.Players.FirstOrDefault(p => p.IsYou) is { } me
                && r.Timeline.Count(e => e.Kind == "death") == me.Deaths)   // все смерти известны по времени
                d10 = r.Timeline.Count(e => e.Kind == "death" && e.Time < GamePhases.LaneEnd);
            return new PastFacts(m, m.Position ?? r?.Position ?? m.PositionGuess,
                m.LastHitsAt(GamePhases.LaneEnd) ?? r?.LastHits10, d10);
        }
    }

    /// <summary>По скольким матчам известны линейные цифры — чтобы ИИ не делал выводов из двух игр.</summary>
    private static string? Coverage(List<PastFacts> facts)
    {
        int lh = facts.Count(f => f.Lh10 != null), d10 = facts.Count(f => f.Deaths10 != null), role = facts.Count(f => f.Position != null);
        if (lh == facts.Count && d10 == facts.Count && role == facts.Count) return null;
        return $"из {facts.Count} матчей: роль известна в {role}, добивания к 10:00 — в {lh}, смерти до 10:00 — в {d10}";
    }

    // ------------------------------------------------------------------ текущий матч

    private sealed record Current(Position? Position, int HeroId, int? Lh10, int? Deaths, int? Deaths10, int? Gpm, bool? Won,
        int? Xpm = null, double? Kda = null)
    {
        public static Current Of(MatchReview r, MatchRecord? m)
        {
            var me = r.Players.FirstOrDefault(p => p.IsYou);
            int? deaths10 = m != null ? CoachContext.Deaths10(m) : null;
            if (deaths10 == null && r.Parsed && r.Timeline.Count > 0)
                deaths10 = r.Timeline.Count(e => e.Kind == "death" && e.Time < GamePhases.LaneEnd);
            int? gpm = me != null && me.Gpm > 0 ? me.Gpm : m != null && m.Gpm > 0 ? m.Gpm : null;
            bool? won = me != null && r.RadiantWin is bool rw ? rw == me.IsRadiant
                : m != null && m.Result != MatchResult.Unknown ? m.Result == MatchResult.Win : null;
            int? xpm = me != null && me.Xpm > 0 ? me.Xpm : m != null && m.Xpm > 0 ? m.Xpm : null;
            double? kda = me != null ? CoachContext.Kda(me.Kills, me.Deaths, me.Assists)
                : m != null ? CoachContext.Kda(m.Kills, m.Deaths, m.Assists) : null;
            return new Current(r.Position ?? m?.Position ?? m?.PositionGuess, r.HeroId > 0 ? r.HeroId : m?.HeroId ?? 0,
                r.LastHits10 ?? m?.LastHitsAt(GamePhases.LaneEnd), me?.Deaths ?? m?.Deaths, deaths10 ?? m?.DeathsBefore10, gpm, won, xpm, kda);
        }

        /// <summary>Ошибка в этом матче по данным разбора, когда записи матча нет.</summary>
        public bool? HasMistake(string kind) => kind switch
        {
            "deaths" when Deaths is int d => d >= PlayerReport.DeathLimit(Position),
            "early_deaths" when Deaths10 is int d10 => d10 >= 3,
            "lh10" when Lh10 is int lh && MatchReviewBuilder.LastHitTarget(Position) is int t => lh < t * 0.75,
            _ => null,
        };
    }

    /// <summary>Смерти до 10:00 — только если линия записана полностью (иначе неизвестно).</summary>
    private static int? Deaths10(MatchRecord m) =>
        m.FromGsi && m.Covers(0, GamePhases.LaneEnd) && m.UnlocatedDeaths == 0
            ? m.DeathEvents.Count(d => d.Clock < GamePhases.LaneEnd) : null;

    // ------------------------------------------------------------------ базовая линия

    private static Dictionary<string, object?>? Baseline(List<PastFacts> pool, Current now, string basis)
    {
        var d = new Dictionary<string, object?> { ["basis"] = basis, ["matches"] = pool.Count };
        Pair(d, "last_hits_10min", Avg(pool.Select(f => f.Lh10)), now.Lh10, pool.Count, false);
        Pair(d, "deaths", Avg(pool.Select(f => (int?)f.M.Deaths)), now.Deaths, pool.Count, true);
        Pair(d, "deaths_before_10min", Avg(pool.Select(f => f.Deaths10)), now.Deaths10, pool.Count, true);
        Pair(d, "gpm", Avg(pool.Select(f => f.M.Gpm > 0 ? (int?)f.M.Gpm : null)), now.Gpm, pool.Count, false);
        Pair(d, "xpm", Avg(pool.Select(f => f.M.Xpm > 0 ? (int?)f.M.Xpm : null)), now.Xpm, pool.Count, false);
        PairD(d, "kda", AvgD(pool.Select(f => (double?)Kda(f.M.Kills, f.M.Deaths, f.M.Assists))), now.Kda, pool.Count);
        var known = pool.Where(f => f.M.Result != MatchResult.Unknown).ToList();
        if (known.Count >= 3)
        {
            int pct = (int)Math.Round(100.0 * known.Count(f => f.M.Result == MatchResult.Win) / known.Count);
            d["win_rate"] = $"{pct}% побед за {known.Count} матчей" + (now.Won is bool w ? (w ? ", этот матч выигран" : ", этот матч проигран") : "");
        }
        return d.Count > 2 ? d : null;
    }

    /// <summary>(Убийства + помощь) / смерти; без смертей — как за одну.</summary>
    internal static double Kda(int k, int d, int a) => (k + a) / (double)Math.Max(1, d);

    private static (double Avg, int N)? AvgD(IEnumerable<double?> values)
    {
        var list = values.OfType<double>().ToList();
        return list.Count >= 3 ? (list.Average(), list.Count) : null;
    }

    private static void PairD(Dictionary<string, object?> d, string key, (double Avg, int N)? usual, double? now, int poolCount)
    {
        if (usual is not { } u) return;
        var text = "обычно " + u.Avg.ToString("0.0", Inv) + (u.N < poolCount ? $" (по {u.N} матчам)" : "");
        d[key] = now is double v ? $"{text}, сейчас {v.ToString("0.0", Inv)}" : $"{text}, в этом матче нет данных";
    }

    private static (double Avg, int N)? Avg(IEnumerable<int?> values)
    {
        var list = values.OfType<int>().ToList();
        return list.Count >= 3 ? (list.Average(), list.Count) : null;
    }

    private static void Pair(Dictionary<string, object?> d, string key, (double Avg, int N)? usual, int? now, int poolCount, bool tenths)
    {
        if (usual is not { } u) return;
        var avg = tenths ? u.Avg.ToString("0.#", Inv) : Math.Round(u.Avg).ToString("0", Inv);
        var text = "обычно " + avg + (u.N < poolCount ? $" (по {u.N} матчам)" : "");
        d[key] = now is int v ? $"{text}, сейчас {v}" : $"{text}, в этом матче нет данных";
    }

    // ------------------------------------------------------------------ тренд

    private static Dictionary<string, object?>? Trend(List<PastFacts> past, Position? pos)
    {
        var t = new Dictionary<string, object?>();
        if (past.Count >= 8)
        {
            double r = past.Take(5).Average(f => f.M.Deaths), p = past.Skip(5).Take(5).Average(f => f.M.Deaths);
            t["deaths_per_match"] = $"{p.ToString("0.#", Inv)} → {r.ToString("0.#", Inv)} ({Verdict(p - r, 0.8)})";
        }
        // добивания — только на той же роли (у саппорта и кора разные числа)
        var lh = past.Where(f => pos == null || f.Position == pos).Select(f => f.Lh10).OfType<int>().ToList();
        if (pos is not (Position.SoftSupport or Position.HardSupport) && lh.Count >= 8)
        {
            double r = lh.Take(5).Average(), p = lh.Skip(5).Take(5).Average();
            t["last_hits_10min"] = $"{Math.Round(p).ToString("0", Inv)} → {Math.Round(r).ToString("0", Inv)} ({Verdict(r - p, Math.Max(3, p * 0.08))})";
        }
        if (t.Count == 0) return null;
        t["period"] = "5 предыдущих матчей → 5 последних";
        return t;
    }

    /// <summary>gain &gt; 0 — стало лучше.</summary>
    private static string Verdict(double gain, double step) => gain >= step ? "лучше" : gain <= -step ? "хуже" : "так же";

    // ------------------------------------------------------------------ цель

    private static string GoalName(CoachGoal g, Func<string, string>? itemName) => g.Kind switch
    {
        // те же формулировки, что в интерфейсе (StringsExtra goal_*), всегда по-русски — для нейросети
        GoalKind.GoldOnDeath => $"Не умирать с {g.Target}+ золота при себе",
        GoalKind.FewerDeaths => $"Не больше {g.Target} смертей за игру",
        GoalKind.LastHits10 => $"{g.Target} добиваний к 10:00",
        GoalKind.CarryTeleport => $"Всегда носить свиток телепорта (смертей без телепорта после 5:00 — не больше {g.Target})",
        GoalKind.CourierStash => "Сразу отправлять покупки курьером",
        GoalKind.ItemTiming => $"{(g.ItemKey == null ? "предмет" : itemName?.Invoke(g.ItemKey) ?? g.ItemKey)} к {MatchReviewBuilder.Clock(g.Target)}",
        _ => g.Kind.ToString(),
    };

    // ------------------------------------------------------------------ прошлые ответы ИИ

    /// <summary>Задание из ответа ИИ: строка после «Задание на следующую игру:» (или старого «В следующей игре:»).</summary>
    public static string? ExtractTask(string? aiText) => Section(aiText, TaskMarkers, 1, 200);

    /// <summary>Главные ошибки из ответа ИИ, коротко (до 300 символов).</summary>
    public static string? ExtractMistakes(string? aiText) => Section(aiText, MistakeMarkers, 3, 300);

    private static readonly Regex Numbering = new(@"^\d{1,2}[.)]\s*", RegexOptions.Compiled);

    private static string Clean(string line)
    {
        var t = line.Replace("**", "").Trim();
        t = t.TrimStart('#', '-', '•', '*', ' ', '\t').Trim();
        return Numbering.Replace(t, "").Trim();
    }

    private static bool IsHeader(string line, string[] markers, out string rest)
    {
        rest = "";
        var t = line.Replace("**", "").Trim().TrimStart('#', ' ', '\t');
        t = Numbering.Replace(t, "").Trim();
        foreach (var m in markers)
        {
            if (!t.StartsWith(m, StringComparison.OrdinalIgnoreCase)) continue;
            var after = t[m.Length..].TrimStart();
            if (after.Length == 0) return true;
            if (after[0] != ':') continue;
            rest = Clean(after[1..]);
            return true;
        }
        return false;
    }

    private static string? Section(string? text, string[] markers, int maxItems, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var lines = text.Replace("\r", "").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (!IsHeader(lines[i], markers, out var rest)) continue;
            var items = new List<string>();
            if (rest.Length > 0) items.Add(rest);
            for (int j = i + 1; j < lines.Length && items.Count < maxItems; j++)
            {
                if (IsHeader(lines[j], AllHeaders, out _)) break;
                var t = Clean(lines[j]);
                if (t.Length > 0) items.Add(t);
            }
            if (items.Count == 0) continue;
            return Cut(string.Join("; ", items), maxLen);
        }
        return null;
    }

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..(max - 1)].TrimEnd() + "…";

    private static string Ago(int n)
    {
        if (n == 1) return "прошлый матч";
        int d = n % 10, h = n % 100;
        var word = d is >= 2 and <= 4 && h is < 12 or > 14 ? "матча" : "матчей";
        return $"{n} {word} назад";
    }

    // ------------------------------------------------------------------ размер

    /// <summary>Уложить выжимку в <see cref="MaxJsonChars"/>: сначала убрать второстепенное, потом укоротить задания.</summary>
    private static void Shrink(Dictionary<string, object?> c)
    {
        foreach (var key in new[] { "data_coverage", "previous_ai_mistakes", "hero_baseline", "trend" })
        {
            if (ToJson(c).Length <= MaxJsonChars) return;
            c.Remove(key);
        }
        while (ToJson(c).Length > MaxJsonChars && c.TryGetValue("previous_ai_tasks", out var v) && v is List<string> { Count: > 1 } list)
            list.RemoveAt(list.Count - 1);
        if (ToJson(c).Length > MaxJsonChars && c.TryGetValue("recurring_mistakes", out var r) && r is List<string> { Count: > 1 } rec)
            rec.RemoveRange(1, rec.Count - 1);
    }
}
