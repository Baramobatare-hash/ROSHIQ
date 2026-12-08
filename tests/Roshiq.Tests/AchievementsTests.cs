using Roshiq.Core.Models;
using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.38: ачивки — подсчёт по истории матчей, серии, секретные, уровень и рамка, хранение полученных.</summary>
public class AchievementsTests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static MatchRecord M(int i, MatchResult r, int deaths = 5, int kills = 5, int assists = 5, int minutes = 35,
        int lh = 150, int? deathsBefore10 = 1, Dictionary<string, int>? items = null, int[]? deathClocks = null, DateTime? start = null)
    {
        var m = new MatchRecord
        {
            Id = "m" + i, MatchId = (7000000000L + i).ToString(), Source = "GSI",
            StartedUtc = start ?? T0.AddHours(i), Result = r, DurationSec = minutes * 60,
            Kills = kills, Deaths = deaths, Assists = assists, LastHits = lh, DeathsBefore10 = deathsBefore10,
            ItemTimings = items ?? new(),
        };
        foreach (var c in deathClocks ?? Array.Empty<int>()) m.DeathEvents.Add(new DeathEvent { Clock = c });
        return m;
    }

    private static AchievementState S(AchievementSummary s, string id) => s.All.Single(a => a.Def.Id == id);

    private static AchievementSummary Eval(IEnumerable<MatchRecord> h, IEnumerable<(bool, DateTime)>? goals = null,
        IReadOnlyDictionary<string, DateTime>? remembered = null) =>
        Achievements.Evaluate(h, goals ?? Array.Empty<(bool, DateTime)>(), remembered, utc => utc); // время «местное» = UTC

    [Fact]
    public void Wins_CountOnlyRoshiqMatches_AndUnlockAtTheRightMatch()
    {
        var h = Enumerable.Range(0, 12).Select(i => M(i, i % 2 == 0 ? MatchResult.Win : MatchResult.Loss)).ToList();
        h.Add(new MatchRecord { Id = "imp", Source = "OpenDota", Result = MatchResult.Win, DurationSec = 2400, StartedUtc = T0 });
        h.Add(M(99, MatchResult.Win, minutes: 6)); // ремейк — не в счёт
        var s = Eval(h);
        Assert.True(S(s, "first_win").Unlocked);
        Assert.Equal(T0, S(s, "first_win").UnlockedUtc);
        Assert.False(S(s, "wins_10").Unlocked);
        Assert.Equal(6, S(s, "wins_10").Progress);
        Assert.Equal(10, S(s, "first_win").Def.Points);
    }

    [Fact]
    public void Streaks_BreakOnFail_SkipUnknown()
    {
        var h = new List<MatchRecord>
        {
            M(0, MatchResult.Win, deathsBefore10: 0), M(1, MatchResult.Win, deathsBefore10: 0),
            M(2, MatchResult.Loss, deathsBefore10: 2), // рвёт серию
            M(3, MatchResult.Win, deathsBefore10: 0), M(4, MatchResult.Win, deathsBefore10: null), // нет данных — не рвёт
            M(5, MatchResult.Win, deathsBefore10: 0), M(6, MatchResult.Win, deathsBefore10: 0), M(7, MatchResult.Loss, deathsBefore10: 0),
        };
        var s = Eval(h);
        Assert.False(S(s, "safe_lane_5").Unlocked);
        Assert.Equal(4, S(s, "safe_lane_5").Progress);
        h.Add(M(8, MatchResult.Win, deathsBefore10: 0));
        Assert.True(S(Eval(h), "safe_lane_5").Unlocked);
    }

    [Fact]
    public void SkillAchievements()
    {
        var h = new List<MatchRecord>
        {
            M(0, MatchResult.Win, deaths: 0, minutes: 30),                                  // бессмертный
            M(1, MatchResult.Win, minutes: 30, lh: 260),                                    // 8.7 добиваний в минуту
            M(2, MatchResult.Win, kills: 12, assists: 10, deaths: 2),                       // KDA 11
            M(3, MatchResult.Loss, items: new() { ["item_rapier"] = 2400 }),                 // секретная
            M(4, MatchResult.Loss, deathClocks: new[] { 600, 630, 655 }),                   // 3 смерти за минуту
            M(5, MatchResult.Win, minutes: 72),                                             // марафон
        };
        for (int i = 0; i < 5; i++) h.Add(M(10 + i, MatchResult.Win, items: new() { ["item_black_king_bar"] = 19 * 60 }));
        var s = Eval(h);
        foreach (var id in new[] { "deathless", "farmer", "butcher", "rapier_loss", "bad_minute", "marathon", "bkb_5" })
            Assert.True(S(s, id).Unlocked, id);
        Assert.False(S(s, "night_owl").Unlocked);
        Assert.True(S(Eval(new[] { M(0, MatchResult.Win, start: new DateTime(2026, 12, 8, 4, 10, 0, DateTimeKind.Utc)) }), "night_owl").Unlocked);
    }

    [Fact]
    public void Goals_CountAndStreak()
    {
        var g = new List<(bool, DateTime)> { (true, T0), (false, T0.AddDays(1)), (true, T0.AddDays(2)), (true, T0.AddDays(3)) };
        var s = Eval(Array.Empty<MatchRecord>(), g);
        Assert.True(S(s, "goal_3").Unlocked);
        Assert.False(S(s, "goal_streak_3").Unlocked);
        Assert.Equal(2, S(s, "goal_streak_3").Progress);
    }

    [Fact]
    public void BreakWin_NeedsThreeLossesRestAndWin()
    {
        var h = new List<MatchRecord>
        {
            M(0, MatchResult.Loss), M(1, MatchResult.Loss), M(2, MatchResult.Loss),
            M(3, MatchResult.Win, start: T0.AddHours(2).AddMinutes(30)), // меньше двух часов после конца третьего поражения
        };
        Assert.False(S(Eval(h), "break_win").Unlocked);
        h[3] = M(3, MatchResult.Win, start: T0.AddHours(5));
        Assert.True(S(Eval(h), "break_win").Unlocked);
    }

    [Fact]
    public void Remembered_StaysUnlocked_AndLevelFrame()
    {
        var s = Eval(Array.Empty<MatchRecord>(), remembered: new Dictionary<string, DateTime> { ["wins_100"] = T0, ["deathless"] = T0 });
        Assert.True(S(s, "wins_100").Unlocked);
        Assert.Equal(100, s.Points);
        Assert.Equal(1 + 100 / Achievements.PointsPerLevel, s.Level);
        Assert.Equal(AchievementTier.Bronze, s.Frame);
        Assert.Null(Achievements.FrameFor(1));
        Assert.Equal(AchievementTier.Gold, Achievements.FrameFor(9));
        Assert.Equal(17, Achievements.Defs.Count);
        Assert.Equal(Achievements.Defs.Count, Achievements.Defs.Select(d => d.Id).Distinct().Count());
    }

    [Fact]
    public void Store_FirstRunSilent_ThenAnnouncesOnce()
    {
        var path = Path.Combine(Path.GetTempPath(), "ach_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var first = Eval(new[] { M(0, MatchResult.Win) });
            var store = new AchievementStore(path);
            Assert.Empty(store.Remember(first)); // старые ачивки при первом запуске — без уведомлений
            Assert.True(store.Unlocked.ContainsKey("first_win"));

            var h = Enumerable.Range(0, 10).Select(i => M(i, MatchResult.Win)).ToList();
            var fresh = store.Remember(Eval(h));
            Assert.Contains(fresh, d => d.Id == "wins_10");
            Assert.DoesNotContain(fresh, d => d.Id == "first_win");
            Assert.Empty(store.Remember(Eval(h)));

            var reloaded = new AchievementStore(path);
            Assert.True(reloaded.Unlocked.ContainsKey("wins_10"));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
