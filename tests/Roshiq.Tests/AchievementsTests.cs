using Roshiq.Core.Models;
using Roshiq.Recommendations;
using Xunit;

namespace Roshiq.Tests;

/// <summary>0.38: ачивки — подсчёт по истории матчей, серии, секретные, уровень и рамка, хранение полученных.</summary>
public class AchievementsTests
{
    private static readonly DateTime T0 = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static MatchRecord M(int i, MatchResult r, int deaths = 5, int kills = 5, int assists = 5, int minutes = 35,
        int lh = 150, int? deathsBefore10 = 1, Dictionary<string, int>? items = null, int[]? deathClocks = null, DateTime? start = null, int hero = 1)
    {
        var m = new MatchRecord
        {
            Id = "m" + i, MatchId = (7000000000L + i).ToString(), Source = "GSI",
            StartedUtc = start ?? T0.AddHours(i), Result = r, DurationSec = minutes * 60,
            Kills = kills, Deaths = deaths, Assists = assists, LastHits = lh, DeathsBefore10 = deathsBefore10,
            ItemTimings = items ?? new(), HeroId = hero,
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
    public void LaneAndCareful_DoNotNeedARow_SkipUnknown()
    {
        var h = new List<MatchRecord>
        {
            M(0, MatchResult.Win, deathsBefore10: 0), M(1, MatchResult.Loss, deathsBefore10: 2, deaths: 9),
            M(2, MatchResult.Win, deathsBefore10: null), M(3, MatchResult.Loss, deathsBefore10: 0, deaths: 9),
            M(4, MatchResult.Win, deaths: 5), M(5, MatchResult.Win, deaths: 5, minutes: 15), // короче 20 минут — не в счёт
        };
        var s = Eval(h);
        Assert.Equal(2, S(s, "safe_lane_5").Progress);
        Assert.Equal(3, S(s, "careful_5").Progress);
        h.Add(M(6, MatchResult.Loss, deathsBefore10: 0));
        h.Add(M(7, MatchResult.Loss));
        s = Eval(h);
        Assert.True(S(s, "safe_lane_5").Unlocked);
        Assert.True(S(s, "careful_5").Unlocked);
        Assert.Equal(T0.AddHours(7), S(s, "careful_5").UnlockedUtc);
    }

    [Fact]
    public void WinStreak_NeedsThreeInARow()
    {
        var h = new List<MatchRecord> { M(0, MatchResult.Win), M(1, MatchResult.Win), M(2, MatchResult.Loss), M(3, MatchResult.Win), M(4, MatchResult.Win) };
        Assert.False(S(Eval(h), "win_streak_3").Unlocked);
        Assert.Equal(2, S(Eval(h), "win_streak_3").Progress);
        h.Add(M(5, MatchResult.Win));
        Assert.True(S(Eval(h), "win_streak_3").Unlocked);
    }

    [Fact]
    public void WidePool_CountsDifferentWonHeroes()
    {
        var h = new[] { 1, 1, 2, 3, 4 }.Select((hero, i) => M(i, MatchResult.Win, hero: hero)).ToList();
        h.Add(M(10, MatchResult.Loss, hero: 5));
        h.Add(M(11, MatchResult.Win, hero: 0)); // герой неизвестен
        Assert.Equal(4, S(Eval(h), "pool_5").Progress);
        h.Add(M(12, MatchResult.Win, hero: 6));
        Assert.True(S(Eval(h), "pool_5").Unlocked);
        Assert.Equal(5, S(Eval(h), "pool_10").Progress);
    }

    [Fact]
    public void JobAndAssists_WorkForCoreAndSupport()
    {
        var h = new List<MatchRecord>
        {
            M(0, MatchResult.Win, lh: 175, minutes: 35, assists: 3),  // кор: 5 в минуту
            M(1, MatchResult.Loss, lh: 20, minutes: 40, assists: 20), // саппорт
            M(2, MatchResult.Win, lh: 174, minutes: 35, assists: 19), // чуть-чуть не хватило
            M(3, MatchResult.Win, lh: 120, minutes: 24, assists: 8),  // слишком короткий для добиваний
        };
        Assert.Equal(2, S(Eval(h), "role_3").Progress);
        Assert.Equal(50, S(Eval(h), "assists_100").Progress);
        h.Add(M(4, MatchResult.Loss, assists: 55));
        var s = Eval(h);
        Assert.True(S(s, "role_3").Unlocked);
        Assert.True(S(s, "assists_100").Unlocked);
        Assert.Equal(100, S(s, "assists_100").Progress);
    }

    [Fact]
    public void SkillAchievements()
    {
        var one = (MatchRecord m) => Eval(new[] { m });
        var clean = one(M(0, MatchResult.Win, deaths: 0, minutes: 20));
        Assert.True(S(clean, "deathless").Unlocked);
        Assert.True(S(clean, "survivor").Unlocked);
        Assert.False(S(one(M(0, MatchResult.Win, deaths: 0, minutes: 19)), "survivor").Unlocked);
        Assert.True(S(one(M(0, MatchResult.Loss, deaths: 3)), "survivor").Unlocked);
        Assert.False(S(one(M(0, MatchResult.Win, deaths: 4)), "survivor").Unlocked);

        var five = one(M(0, MatchResult.Win, kills: 10, assists: 10, deaths: 4));
        Assert.True(S(five, "butcher").Unlocked);
        Assert.False(S(five, "kda_10").Unlocked);
        Assert.True(S(one(M(0, MatchResult.Win, kills: 12, assists: 8, deaths: 2)), "kda_10").Unlocked);
        Assert.False(S(one(M(0, MatchResult.Win, kills: 7, assists: 7, deaths: 0)), "butcher").Unlocked); // меньше 15

        var bkb = Enumerable.Range(0, 3).Select(i => M(i, MatchResult.Loss, items: new() { ["item_black_king_bar"] = 25 * 60 })).ToList();
        Assert.True(S(Eval(bkb), "bkb_5").Unlocked);
        bkb[2] = M(2, MatchResult.Loss, items: new() { ["item_black_king_bar"] = 25 * 60 + 1 });
        Assert.Equal(2, S(Eval(bkb), "bkb_5").Progress);
    }

    [Fact]
    public void Secrets()
    {
        Assert.True(S(Eval(new[] { M(0, MatchResult.Loss, deathClocks: new[] { 600, 630, 655 }) }), "bad_minute").Unlocked);
        var fifty = Eval(new[] { M(0, MatchResult.Loss, minutes: 50) });
        Assert.True(S(fifty, "long_50").Unlocked);
        Assert.False(S(fifty, "marathon").Unlocked);
        Assert.True(S(Eval(new[] { M(0, MatchResult.Loss, minutes: 60) }), "marathon").Unlocked);
        Assert.False(S(fifty, "night_owl").Unlocked);
        Assert.True(S(Eval(new[] { M(0, MatchResult.Win, start: new DateTime(2026, 12, 8, 4, 10, 0, DateTimeKind.Utc)) }), "night_owl").Unlocked);
    }

    [Fact]
    public void Goals_CountWithoutARow()
    {
        var g = new List<(bool, DateTime)> { (true, T0), (false, T0.AddDays(1)), (true, T0.AddDays(2)), (true, T0.AddDays(3)) };
        var s = Eval(Array.Empty<MatchRecord>(), g);
        Assert.True(S(s, "goal_3").Unlocked);
        Assert.Equal(3, S(s, "goal_5").Progress);
    }

    [Fact]
    public void Comeback_WinRightAfterTwoLosses()
    {
        var h = new List<MatchRecord> { M(0, MatchResult.Loss), M(1, MatchResult.Win), M(2, MatchResult.Loss), M(3, MatchResult.Win) };
        Assert.False(S(Eval(h), "break_win").Unlocked);
        h.AddRange(new[] { M(4, MatchResult.Loss), M(5, MatchResult.Loss), M(6, MatchResult.Win) });
        Assert.True(S(Eval(h), "break_win").Unlocked);
        Assert.Equal(T0.AddHours(6), S(Eval(h), "break_win").UnlockedUtc);
    }

    [Fact]
    public void Retired_StayForThoseWhoEarnedThem_AndAreHiddenFromOthers()
    {
        var retired = Achievements.Retired.Select(d => d.Id).ToList();
        Assert.DoesNotContain(Eval(Array.Empty<MatchRecord>()).All, a => retired.Contains(a.Def.Id));
        var s = Eval(Array.Empty<MatchRecord>(), remembered: new Dictionary<string, DateTime> { ["wins_100"] = T0, ["rapier_loss"] = T0, ["unknown"] = T0 });
        Assert.Equal(60, s.Points);
        Assert.True(S(s, "wins_100").Unlocked);
        Assert.Equal(Achievements.Defs.Count + 2, s.All.Count);
        Assert.Empty(retired.Intersect(Achievements.Defs.Select(d => d.Id)));
    }

    [Fact]
    public void EveryAchievement_HasNameAndConditionInBothLanguages()
    {
        foreach (var d in Achievements.Defs.Concat(Achievements.Retired))
            foreach (var key in new[] { $"ach_{d.Id}_name", $"ach_{d.Id}_desc" })
                Assert.NotEqual(key, Roshiq.Core.Localization.Loc.T(key));
    }

    [Fact]
    public void Remembered_StaysUnlocked_AndLevelFrame()
    {
        var s = Eval(Array.Empty<MatchRecord>(), remembered: new Dictionary<string, DateTime> { ["wins_50"] = T0, ["deathless"] = T0 });
        Assert.True(S(s, "wins_50").Unlocked);
        Assert.Equal(100, s.Points);
        Assert.Equal(1 + 100 / Achievements.PointsPerLevel, s.Level);
        Assert.Equal(AchievementTier.Bronze, s.Frame);
        Assert.Null(Achievements.FrameFor(1));
        Assert.Equal(AchievementTier.Gold, Achievements.FrameFor(9));
        Assert.Equal(23, Achievements.Defs.Count);
        Assert.Equal(Achievements.Defs.Count, Achievements.Defs.Select(d => d.Id).Distinct().Count());
        // золотую рамку можно получить и без «Бессмертного»
        int max = Achievements.Defs.Where(d => d.Id != "deathless").Sum(d => d.Points);
        Assert.Equal(AchievementTier.Gold, Achievements.FrameFor(1 + max / Achievements.PointsPerLevel));
    }

    [Fact]
    public void OnlyMatchesAfterSince_Count()
    {
        var h = Enumerable.Range(0, 12).Select(i => M(i, MatchResult.Win)).ToList(); // T0 … T0+11ч
        var s = Achievements.Evaluate(h, Array.Empty<(bool, DateTime)>(), since: T0.AddHours(5).AddMinutes(1), toLocal: u => u);
        Assert.Equal(6, S(s, "wins_10").Progress);
        Assert.False(S(s, "wins_10").Unlocked);
        Assert.Equal(T0.AddHours(6), S(s, "first_win").UnlockedUtc);
        var goals = new List<(bool, DateTime)> { (true, T0), (true, T0.AddHours(1)), (true, T0.AddHours(8)) };
        Assert.Equal(1, S(Achievements.Evaluate(h, goals, since: T0.AddHours(5)), "goal_3").Progress);
    }

    [Fact]
    public void Store_StartsCountingNow_ResetsOldFormat_AnnouncesOnce()
    {
        var path = Path.Combine(Path.GetTempPath(), "ach_" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            // файл 0.38.0: просто словарь ачивок, выданных за старые матчи — сбрасывается
            File.WriteAllText(path, "{\"wins_100\":\"2026-12-01T00:00:00Z\"}");
            var now = T0.AddDays(3);
            var store = new AchievementStore(path, now);
            Assert.Empty(store.Unlocked);
            Assert.Equal(now, store.Since);

            var old = Enumerable.Range(0, 10).Select(i => M(i, MatchResult.Win)).ToList(); // до Since
            var s = Achievements.Evaluate(old, Array.Empty<(bool, DateTime)>(), store.Unlocked, since: store.Since);
            Assert.Empty(store.Remember(s));

            var fresh = M(100, MatchResult.Win, start: now.AddHours(1));
            s = Achievements.Evaluate(old.Append(fresh), Array.Empty<(bool, DateTime)>(), store.Unlocked, since: store.Since);
            var got = store.Remember(s);
            Assert.Single(got);
            Assert.Equal("first_win", got[0].Id);
            Assert.Empty(store.Remember(s));

            var reloaded = new AchievementStore(path, now.AddDays(10));
            Assert.Equal(now, reloaded.Since); // отсчёт не сдвигается при перезапуске
            Assert.True(reloaded.Unlocked.ContainsKey("first_win"));
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
