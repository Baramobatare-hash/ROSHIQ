using System.Text.Json;
using Roshiq.Core.Diagnostics;
using Roshiq.Core.Models;
using Roshiq.Core.Settings;

namespace Roshiq.Recommendations;

/// <summary>Редкость ачивки: от неё зависят очки и цвет значка.</summary>
public enum AchievementTier { Bronze, Silver, Gold }

/// <summary>Описание ачивки. Название и условие — в строках ach_{Id}_name / ach_{Id}_desc.</summary>
public sealed record AchievementDef(string Id, AchievementTier Tier, bool Secret, int Target)
{
    public int Points => Tier switch { AchievementTier.Gold => 50, AchievementTier.Silver => 25, _ => 10 };
}

/// <summary>Состояние ачивки по истории: получена ли (и когда), прогресс к цели.</summary>
public sealed record AchievementState(AchievementDef Def, bool Unlocked, DateTime? UnlockedUtc, int Progress)
{
    public int Target => Def.Target;
}

/// <summary>Итог: все ачивки, очки, уровень ROSHIQ и рамка карточки «Поделиться».</summary>
public sealed record AchievementSummary(IReadOnlyList<AchievementState> All, int Points, int Level, int PointsInLevel, AchievementTier? Frame)
{
    public int Unlocked => All.Count(a => a.Unlocked);
}

/// <summary>
/// 0.38: ачивки. Считаются только по матчам, записанным ROSHIQ (GSI), у себя на компьютере — без сервера.
/// 0.38.1: и только с момента, когда у игрока появились ачивки (<see cref="AchievementStore.Since"/>) — старые матчи не в счёт.
/// Ачивки про рост и навыки, а не про количество часов; секретные — шуточные. Ничего, что высмеивало бы игрока.
/// Ачивка, раз полученная, не пропадает, даже если матч потом удалён (это помнит <see cref="AchievementStore"/>).
/// </summary>
public static class Achievements
{
    public const int PointsPerLevel = 40;
    /// <summary>Короче — матч не засчитывается (ранний выход, ремейк).</summary>
    public const int MinDurationSec = 10 * 60;

    public static readonly IReadOnlyList<AchievementDef> Defs = new AchievementDef[]
    {
        new("first_win", AchievementTier.Bronze, false, 1),
        new("wins_10", AchievementTier.Bronze, false, 10),
        new("wins_50", AchievementTier.Silver, false, 50),
        new("wins_100", AchievementTier.Gold, false, 100),
        new("goal_3", AchievementTier.Silver, false, 3),
        new("goal_streak_3", AchievementTier.Gold, false, 3),
        new("safe_lane_5", AchievementTier.Silver, false, 5),
        new("careful_5", AchievementTier.Silver, false, 5),
        new("deathless", AchievementTier.Gold, false, 1),
        new("farmer", AchievementTier.Silver, false, 1),
        new("bkb_5", AchievementTier.Silver, false, 5),
        new("butcher", AchievementTier.Silver, false, 1),
        new("break_win", AchievementTier.Silver, false, 1),
        new("night_owl", AchievementTier.Bronze, true, 1),
        new("rapier_loss", AchievementTier.Bronze, true, 1),
        new("bad_minute", AchievementTier.Bronze, true, 1),
        new("marathon", AchievementTier.Silver, true, 1),
    };

    /// <summary>Матч засчитывается: записан ROSHIQ, известен результат, не ремейк.</summary>
    public static bool Counts(MatchRecord m) => m.FromGsi && m.Result != MatchResult.Unknown && m.DurationSec >= MinDurationSec;

    /// <summary>
    /// Посчитать ачивки по истории. <paramref name="history"/> — в любом порядке; <paramref name="goalResults"/> — результаты
    /// целей на игру (выполнена/нет, время); <paramref name="remembered"/> — ачивки, полученные раньше (не пропадают);
    /// <paramref name="toLocal"/> — перевод UTC в местное время (для «ночных» ачивок; по умолчанию — время компьютера);
    /// <paramref name="since"/> — считать только матчи и цели после этого момента (UTC).
    /// </summary>
    public static AchievementSummary Evaluate(IEnumerable<MatchRecord> history, IEnumerable<(bool Achieved, DateTime Utc)> goalResults,
        IReadOnlyDictionary<string, DateTime>? remembered = null, Func<DateTime, DateTime>? toLocal = null, DateTime? since = null)
    {
        var from = since ?? DateTime.MinValue;
        var games = history.Where(m => Counts(m) && AsUtc(m.StartedUtc) >= from).OrderBy(m => m.StartedUtc).ToList();
        var goals = goalResults.Where(g => AsUtc(g.Utc) >= from).OrderBy(g => g.Utc).ToList();
        toLocal ??= utc => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime();
        var states = new List<AchievementState>();
        foreach (var def in Defs)
        {
            var (progress, unlockedAt) = def.Id switch
            {
                "first_win" or "wins_10" or "wins_50" or "wins_100" => Count(games, def.Target, m => m.Result == MatchResult.Win),
                "goal_3" => CountGoals(goals, def.Target),
                "goal_streak_3" => StreakGoals(goals, def.Target),
                "safe_lane_5" => Streak(games, def.Target, m => m.DeathsBefore10 == 0, m => m.DeathsBefore10 != null),
                "careful_5" => Streak(games, def.Target, m => m.Deaths <= 3, m => m.DurationSec >= 20 * 60),
                "deathless" => Count(games, 1, m => m.Deaths == 0 && m.DurationSec >= 20 * 60),
                "farmer" => Count(games, 1, m => m.DurationSec >= 25 * 60 && m.LastHits / (m.DurationSec / 60.0) >= 8),
                "bkb_5" => Count(games, def.Target, m => Timing(m, "black_king_bar") is int t && t <= 20 * 60),
                "butcher" => Count(games, 1, m => m.Kills + m.Assists >= 15 && (m.Kills + m.Assists) / (double)Math.Max(1, m.Deaths) >= 10),
                "break_win" => BreakWin(games),
                "night_owl" => Count(games, 1, m => toLocal(m.StartedUtc).Hour is >= 3 and < 5),
                "rapier_loss" => Count(games, 1, m => m.Result == MatchResult.Loss && Timing(m, "rapier") != null),
                "bad_minute" => Count(games, 1, ThreeDeathsInAMinute),
                "marathon" => Count(games, 1, m => m.DurationSec >= 70 * 60),
                _ => (0, (DateTime?)null),
            };
            DateTime? rememberedAt = remembered != null && remembered.TryGetValue(def.Id, out var r) ? r : null;
            var when = unlockedAt ?? rememberedAt;
            states.Add(new AchievementState(def, when != null, when, Math.Min(def.Target, when != null ? def.Target : progress)));
        }
        int points = states.Where(s => s.Unlocked).Sum(s => s.Def.Points);
        int level = 1 + points / PointsPerLevel;
        return new AchievementSummary(states, points, level, points % PointsPerLevel, FrameFor(level));
    }

    /// <summary>Рамка карточки «Поделиться» по уровню: 2 — бронза, 5 — серебро, 9 — золото.</summary>
    public static AchievementTier? FrameFor(int level) => level switch
    {
        >= 9 => AchievementTier.Gold,
        >= 5 => AchievementTier.Silver,
        >= 2 => AchievementTier.Bronze,
        _ => null
    };

    /// <summary>Ачивки, полученные именно в этом матче (для уведомления и карточки).</summary>
    public static IReadOnlyList<AchievementDef> NewIn(AchievementSummary before, AchievementSummary after) =>
        after.All.Where(a => a.Unlocked && before.All.FirstOrDefault(b => b.Def.Id == a.Def.Id) is not { Unlocked: true })
            .Select(a => a.Def).ToList();

    private static DateTime AsUtc(DateTime t) => t.Kind == DateTimeKind.Local ? t.ToUniversalTime() : DateTime.SpecifyKind(t, DateTimeKind.Utc);

    private static int? Timing(MatchRecord m, string itemSuffix) =>
        m.ItemTimings.Where(kv => kv.Key.EndsWith(itemSuffix, StringComparison.OrdinalIgnoreCase)).Select(kv => (int?)kv.Value).Min();

    private static bool ThreeDeathsInAMinute(MatchRecord m)
    {
        var clocks = m.DeathEvents.Select(d => d.Clock).OrderBy(c => c).ToList();
        for (int i = 2; i < clocks.Count; i++)
            if (clocks[i] - clocks[i - 2] <= 60) return true;
        return false;
    }

    /// <summary>Сколько матчей подходят (до target) и когда набралось target.</summary>
    private static (int, DateTime?) Count(List<MatchRecord> games, int target, Func<MatchRecord, bool> ok)
    {
        int n = 0;
        foreach (var m in games)
            if (ok(m) && ++n >= target) return (target, m.StartedUtc);
        return (n, null);
    }

    /// <summary>
    /// Серия подряд: <paramref name="ok"/> — матч продолжает серию; матчи, где <paramref name="applies"/> ложно
    /// (нет данных, слишком короткий), серию не рвут и не продолжают. Прогресс — текущая серия.
    /// </summary>
    private static (int, DateTime?) Streak(List<MatchRecord> games, int target, Func<MatchRecord, bool> ok, Func<MatchRecord, bool> applies)
    {
        int run = 0;
        foreach (var m in games)
        {
            if (!applies(m)) continue;
            run = ok(m) ? run + 1 : 0;
            if (run >= target) return (target, m.StartedUtc);
        }
        return (run, null);
    }

    private static (int, DateTime?) CountGoals(List<(bool Achieved, DateTime Utc)> goals, int target)
    {
        int n = 0;
        foreach (var g in goals)
            if (g.Achieved && ++n >= target) return (target, g.Utc);
        return (n, null);
    }

    private static (int, DateTime?) StreakGoals(List<(bool Achieved, DateTime Utc)> goals, int target)
    {
        int run = 0;
        foreach (var g in goals)
        {
            run = g.Achieved ? run + 1 : 0;
            if (run >= target) return (target, g.Utc);
        }
        return (run, null);
    }

    /// <summary>«Знает, когда остановиться»: после трёх поражений подряд — перерыв от двух часов, и следующий матч выигран.</summary>
    private static (int, DateTime?) BreakWin(List<MatchRecord> games)
    {
        for (int i = 3; i < games.Count; i++)
        {
            var last = games[i - 1];
            bool threeLosses = games.Skip(i - 3).Take(3).All(m => m.Result == MatchResult.Loss);
            bool rested = games[i].StartedUtc - last.StartedUtc.AddSeconds(last.DurationSec) >= TimeSpan.FromHours(2);
            if (threeLosses && rested && games[i].Result == MatchResult.Win) return (1, games[i].StartedUtc);
        }
        return (0, null);
    }
}

/// <summary>
/// Ачивки игрока (achievements.json): с какого момента они считаются и какие уже получены. Нужен, чтобы ачивка
/// не пропала, если матч удалили, и чтобы уведомление о новой ачивке пришло один раз.
/// 0.38.1: при первом запуске (или если файл от 0.38.0, где ачивки выдавались за старые матчи) отсчёт начинается
/// заново — с этого момента, полученные «за прошлое» ачивки сбрасываются.
/// </summary>
public sealed class AchievementStore
{
    private sealed class FileData
    {
        public DateTime Since { get; set; }
        public Dictionary<string, DateTime> Unlocked { get; set; } = new();
    }

    private readonly string _path;
    private readonly object _sync = new();
    private Dictionary<string, DateTime> _unlocked = new();

    public AchievementStore(string path, DateTime? nowUtc = null)
    {
        _path = path;
        FileData? data = null;
        try
        {
            if (File.Exists(path))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                // формат 0.38.0 — просто словарь ачивок без Since: выдан за старые матчи, начинаем заново
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(nameof(FileData.Since), out _))
                    data = JsonSerializer.Deserialize<FileData>(doc.RootElement.GetRawText());
                else
                    Log.Info("Ачивки: файл старого формата — отсчёт начинается заново с этого обновления");
            }
        }
        catch (Exception ex) { Log.Warn("Ачивки: файл повреждён, отсчёт начинается заново: " + ex.Message); }
        if (data == null || data.Since == default)
        {
            Since = DateTime.SpecifyKind(nowUtc ?? DateTime.UtcNow, DateTimeKind.Utc);
            Save();
        }
        else
        {
            Since = DateTime.SpecifyKind(data.Since, DateTimeKind.Utc);
            _unlocked = data.Unlocked ?? new();
        }
    }

    /// <summary>С этого момента (UTC) считаются матчи и цели для ачивок.</summary>
    public DateTime Since { get; }

    public IReadOnlyDictionary<string, DateTime> Unlocked { get { lock (_sync) return new Dictionary<string, DateTime>(_unlocked); } }

    /// <summary>Запомнить полученные ачивки. Возвращает те, что получены впервые (для уведомления).</summary>
    public IReadOnlyList<AchievementDef> Remember(AchievementSummary summary)
    {
        lock (_sync)
        {
            var fresh = summary.All.Where(a => a.Unlocked && !_unlocked.ContainsKey(a.Def.Id)).ToList();
            if (fresh.Count == 0) return Array.Empty<AchievementDef>();
            foreach (var a in fresh) _unlocked[a.Def.Id] = a.UnlockedUtc ?? DateTime.UtcNow;
            Save();
            return fresh.Select(a => a.Def).ToList();
        }
    }

    private void Save()
    {
        try { AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(new FileData { Since = Since, Unlocked = _unlocked })); }
        catch (Exception ex) { Log.Warn("Ачивки: не удалось сохранить: " + ex.Message); }
    }
}
